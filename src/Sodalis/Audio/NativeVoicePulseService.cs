using System.Diagnostics;
using System.Speech.Synthesis;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Sodalis.Capture;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Personality;

namespace Sodalis.Audio;

public sealed record NativeVoicePulseStatus(
    bool Running,
    bool Supported,
    string? Microphone,
    string? CablePlayback,
    DateTimeOffset? LastPulseAt,
    DateTimeOffset? NextPulseAt,
    string? LastError);

public sealed class NativeVoicePulseService : IAsyncDisposable
{
    private const int SampleRate = 48000;
    private const int BitsPerSample = 16;
    private const int Channels = 1;

    private readonly AppSettings _settings;
    private readonly CaptureCoordinator _coordinator;
    private readonly AppLog _log;
    private readonly SolCharacterDirector _characterDirector = new();
    private readonly object _stateGate = new();
    private readonly Random _random = new();

    private WaveInEvent? _microphoneCapture;
    private WaveOutEvent? _cableOutput;
    private BufferedWaveProvider? _microphoneBuffer;
    private BufferedWaveProvider? _cueBuffer;
    private MMDeviceEnumerator? _deviceEnumerator;
    private List<MMDevice> _renderDevices = [];
    private CancellationTokenSource? _runCancellation;
    private Task? _pulseLoop;
    private DateTimeOffset _lastConversationalActivityAt;
    private DateTimeOffset _nextPulseAt;
    private TimeSpan _currentInterval;
    private double _microphonePeak;
    private NativeVoicePulseStatus _status = new(
        false,
        false,
        null,
        null,
        null,
        null,
        "Native Voice pulse has not been initialized.");

    public NativeVoicePulseService(
        AppSettings settings,
        CaptureCoordinator coordinator,
        AppLog log)
    {
        _settings = settings;
        _coordinator = coordinator;
        _log = log;
        _lastConversationalActivityAt = DateTimeOffset.UtcNow;
        _currentInterval = NextInterval();
        _nextPulseAt = _lastConversationalActivityAt + _currentInterval;
        RefreshSupportStatus();
    }

    public NativeVoicePulseStatus GetStatus()
    {
        lock (_stateGate)
        {
            return _status;
        }
    }

    public void Start()
    {
        lock (_stateGate)
        {
            if (_status.Running)
            {
                return;
            }
        }

        RefreshSupportStatus();
        var support = GetStatus();
        if (!support.Supported)
        {
            throw new InvalidOperationException(
                support.LastError ?? "The Native Voice audio bridge is unavailable.");
        }

        var microphoneNumber = FindWaveInDevice(_settings.NativeVoicePhysicalMicrophoneContains);
        var cableNumber = FindWaveOutDevice(_settings.NativeVoiceCablePlaybackContains);
        var format = new WaveFormat(SampleRate, BitsPerSample, Channels);

        _microphoneBuffer = new BufferedWaveProvider(format)
        {
            BufferDuration = TimeSpan.FromSeconds(2),
            DiscardOnBufferOverflow = true,
            ReadFully = true,
        };
        _cueBuffer = new BufferedWaveProvider(format)
        {
            BufferDuration = TimeSpan.FromSeconds(10),
            DiscardOnBufferOverflow = true,
            ReadFully = true,
        };

        _microphoneCapture = new WaveInEvent
        {
            DeviceNumber = microphoneNumber,
            WaveFormat = format,
            BufferMilliseconds = 40,
            NumberOfBuffers = 3,
        };
        _microphoneCapture.DataAvailable += OnMicrophoneDataAvailable;
        _microphoneCapture.RecordingStopped += OnRecordingStopped;

        _cableOutput = new WaveOutEvent
        {
            DeviceNumber = cableNumber,
            DesiredLatency = 80,
            NumberOfBuffers = 3,
        };
        _cableOutput.Init(new Pcm16MixerWaveProvider(_microphoneBuffer, _cueBuffer));

        _deviceEnumerator = new MMDeviceEnumerator();
        _renderDevices = _deviceEnumerator
            .EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .ToList();

        _lastConversationalActivityAt = DateTimeOffset.UtcNow;
        _currentInterval = NextInterval();
        _nextPulseAt = _lastConversationalActivityAt + _currentInterval;
        _runCancellation = new CancellationTokenSource();
        _cableOutput.Play();
        _microphoneCapture.StartRecording();

        lock (_stateGate)
        {
            _status = _status with
            {
                Running = true,
                LastError = null,
                NextPulseAt = EstimateNextPulseAt(),
            };
        }

        _pulseLoop = Task.Run(() => RunPulseLoopAsync(_runCancellation.Token));
        _log.Info(
            $"Native Voice pulse started: microphone '{support.Microphone}' -> "
            + $"'{support.CablePlayback}', interval "
            + $"{_settings.NativeVoicePulseMinimumSeconds}-"
            + $"{_settings.NativeVoicePulseMaximumSeconds}s.");
    }

    public async Task StopAsync()
    {
        Task? pulseLoop;
        lock (_stateGate)
        {
            if (!_status.Running)
            {
                return;
            }

            _status = _status with
            {
                Running = false,
                NextPulseAt = null,
            };
            pulseLoop = _pulseLoop;
        }

        _runCancellation?.Cancel();
        if (pulseLoop is not null)
        {
            try
            {
                await pulseLoop;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _microphoneCapture?.StopRecording();
        _cableOutput?.Stop();
        DisposeAudioResources();
        _runCancellation?.Dispose();
        _runCancellation = null;
        _log.Info("Native Voice pulse stopped.");
    }

    public async Task TriggerNowAsync(CancellationToken cancellationToken = default)
    {
        await _coordinator.CaptureNowAsync("native-voice-pulse", cancellationToken);
        QueuePulseNow();
    }

    public void TriggerCueNow() => QueuePulseNow();

    private void QueuePulseNow()
    {
        var status = GetStatus();
        if (!status.Running || _cueBuffer is null)
        {
            throw new InvalidOperationException("Native Voice pulse is not running.");
        }

        QueueSynthesizedCue(_cueBuffer);
        var now = DateTimeOffset.UtcNow;
        _lastConversationalActivityAt = now;
        _currentInterval = NextInterval();
        _nextPulseAt = now + _currentInterval;
        lock (_stateGate)
        {
            _status = _status with
            {
                LastPulseAt = now,
                NextPulseAt = EstimateNextPulseAt(),
            };
        }

        _log.Info("Native Voice wake phrase queued.");
    }

    public void RefreshSupportStatus()
    {
        var microphone = FindWaveInDeviceName(
            _settings.NativeVoicePhysicalMicrophoneContains);
        var cable = FindWaveOutDeviceName(
            _settings.NativeVoiceCablePlaybackContains);
        var supported = microphone is not null && cable is not null;
        var error = supported
            ? null
            : BuildMissingDeviceMessage(microphone, cable);

        lock (_stateGate)
        {
            _status = _status with
            {
                Supported = supported,
                Microphone = microphone,
                CablePlayback = cable,
                LastError = error,
            };
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }

    private async Task RunPulseLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var now = DateTimeOffset.UtcNow;
            var microphoneActive =
                Volatile.Read(ref _microphonePeak)
                >= _settings.NativeVoiceMicrophoneActivityThreshold;
            var codexActive = IsCodexOutputActive();
            if (microphoneActive || codexActive)
            {
                _lastConversationalActivityAt = now;
                lock (_stateGate)
                {
                    _status = _status with { NextPulseAt = EstimateNextPulseAt() };
                }
                continue;
            }

            var quietFor = now - _lastConversationalActivityAt;
            var requiredQuiet = TimeSpan.FromMilliseconds(
                _settings.NativeVoiceQuietMilliseconds);
            if (now < _nextPulseAt || quietFor < requiredQuiet)
            {
                continue;
            }

            try
            {
                await TriggerNowAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _lastConversationalActivityAt = now;
                _currentInterval = NextInterval();
                _nextPulseAt = now + _currentInterval;
                lock (_stateGate)
                {
                    _status = _status with
                    {
                        LastError = exception.Message,
                        NextPulseAt = EstimateNextPulseAt(),
                    };
                }

                _log.Warning($"Native Voice pulse deferred: {exception.Message}");
            }
        }
    }

    private void OnMicrophoneDataAvailable(object? sender, WaveInEventArgs eventArgs)
    {
        _microphoneBuffer?.AddSamples(eventArgs.Buffer, 0, eventArgs.BytesRecorded);
        Volatile.Write(
            ref _microphonePeak,
            MeasurePeak(eventArgs.Buffer, eventArgs.BytesRecorded));
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (eventArgs.Exception is null)
        {
            return;
        }

        lock (_stateGate)
        {
            _status = _status with { LastError = eventArgs.Exception.Message };
        }

        _log.Error("Native Voice microphone relay stopped.", eventArgs.Exception);
    }

    private bool IsCodexOutputActive()
    {
        foreach (var renderDevice in _renderDevices)
        {
            try
            {
                var sessions = renderDevice.AudioSessionManager.Sessions;
                for (var index = 0; index < sessions.Count; index++)
                {
                    using var session = sessions[index];
                    var processId = session.GetProcessID;
                    if (processId == 0)
                    {
                        continue;
                    }

                    string processName;
                    try
                    {
                        using var process = Process.GetProcessById((int)processId);
                        processName = process.ProcessName;
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }

                    if (_settings.NativeVoiceOutputProcessNames.Any(
                            candidate => processName.Contains(
                                candidate,
                                StringComparison.OrdinalIgnoreCase))
                        && session.AudioMeterInformation.MasterPeakValue
                            >= _settings.NativeVoiceOutputActivityThreshold)
                    {
                        return true;
                    }
                }
            }
            catch (Exception exception) when (
                exception is InvalidOperationException
                or UnauthorizedAccessException
                or System.Runtime.InteropServices.COMException)
            {
                // Audio sessions can disappear between enumeration and inspection.
            }
        }

        return false;
    }

    private void QueueSynthesizedCue(BufferedWaveProvider target)
    {
        using var waveStream = new MemoryStream();
        using (var synthesizer = new SpeechSynthesizer())
        {
            synthesizer.Rate = 1;
            synthesizer.Volume = 72;
            synthesizer.SetOutputToWaveStream(waveStream);
            synthesizer.Speak(
                _characterDirector.BuildNativePulseCue(
                    _settings.NativeVoicePulsePhrase));
        }

        waveStream.Position = 0;
        using var reader = new WaveFileReader(waveStream);
        using var resampler = new MediaFoundationResampler(
            reader,
            new WaveFormat(SampleRate, BitsPerSample, Channels))
        {
            ResamplerQuality = 60,
        };
        var buffer = new byte[SampleRate * 4];
        int bytesRead;
        while ((bytesRead = resampler.Read(buffer, 0, buffer.Length)) > 0)
        {
            target.AddSamples(buffer, 0, bytesRead);
        }
    }

    private DateTimeOffset EstimateNextPulseAt()
    {
        var floorClearAt = _lastConversationalActivityAt
            + TimeSpan.FromMilliseconds(_settings.NativeVoiceQuietMilliseconds);
        return _nextPulseAt > floorClearAt
            ? _nextPulseAt
            : floorClearAt;
    }

    private TimeSpan NextInterval() =>
        TimeSpan.FromSeconds(
            _random.Next(
                _settings.NativeVoicePulseMinimumSeconds,
                _settings.NativeVoicePulseMaximumSeconds + 1));

    private static double MeasurePeak(byte[] buffer, int bytesRecorded)
    {
        var peak = 0;
        for (var index = 0; index + 1 < bytesRecorded; index += 2)
        {
            var sample = Math.Abs((int)BitConverter.ToInt16(buffer, index));
            peak = Math.Max(peak, sample);
        }

        return peak / 32768d;
    }

    private static int FindWaveInDevice(string contains)
    {
        if (contains.Equals("Windows default", StringComparison.OrdinalIgnoreCase)
            && WaveIn.DeviceCount > 0)
        {
            return 0;
        }

        for (var index = 0; index < WaveIn.DeviceCount; index++)
        {
            if (WaveIn.GetCapabilities(index).ProductName.Contains(
                    contains,
                    StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        throw new InvalidOperationException($"Recording device containing '{contains}' not found.");
    }

    private static string? FindWaveInDeviceName(string contains)
    {
        if (contains.Equals("Windows default", StringComparison.OrdinalIgnoreCase)
            && WaveIn.DeviceCount > 0)
        {
            return WaveIn.GetCapabilities(0).ProductName;
        }

        for (var index = 0; index < WaveIn.DeviceCount; index++)
        {
            var name = WaveIn.GetCapabilities(index).ProductName;
            if (name.Contains(contains, StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        return null;
    }

    private static int FindWaveOutDevice(string contains)
    {
        if (contains.Equals("Windows default", StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        for (var index = -1; index < WaveOut.DeviceCount; index++)
        {
            if (WaveOut.GetCapabilities(index).ProductName.Contains(
                    contains,
                    StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        throw new InvalidOperationException($"Playback device containing '{contains}' not found.");
    }

    private static string? FindWaveOutDeviceName(string contains)
    {
        if (contains.Equals("Windows default", StringComparison.OrdinalIgnoreCase))
        {
            return WaveOut.GetCapabilities(-1).ProductName;
        }

        for (var index = -1; index < WaveOut.DeviceCount; index++)
        {
            var name = WaveOut.GetCapabilities(index).ProductName;
            if (name.Contains(contains, StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        return null;
    }

    private string BuildMissingDeviceMessage(string? microphone, string? cable)
    {
        var missing = new List<string>();
        if (microphone is null)
        {
            missing.Add(
                $"microphone containing '{_settings.NativeVoicePhysicalMicrophoneContains}'");
        }

        if (cable is null)
        {
            missing.Add(
                $"playback endpoint containing '{_settings.NativeVoiceCablePlaybackContains}'");
        }

        return "Missing " + string.Join(" and ", missing)
            + ". Install VB-CABLE, reboot, and keep Native Voice pulse opt-in.";
    }

    private void DisposeAudioResources()
    {
        if (_microphoneCapture is not null)
        {
            _microphoneCapture.DataAvailable -= OnMicrophoneDataAvailable;
            _microphoneCapture.RecordingStopped -= OnRecordingStopped;
            _microphoneCapture.Dispose();
            _microphoneCapture = null;
        }

        _cableOutput?.Dispose();
        _cableOutput = null;
        _microphoneBuffer = null;
        _cueBuffer = null;
        foreach (var renderDevice in _renderDevices)
        {
            renderDevice.Dispose();
        }

        _renderDevices = [];
        _deviceEnumerator?.Dispose();
        _deviceEnumerator = null;
        _pulseLoop = null;
    }
}

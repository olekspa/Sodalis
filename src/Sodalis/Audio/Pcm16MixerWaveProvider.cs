using NAudio.Wave;

namespace Sodalis.Audio;

internal sealed class Pcm16MixerWaveProvider : IWaveProvider
{
    private readonly BufferedWaveProvider _microphone;
    private readonly BufferedWaveProvider _cue;
    private byte[] _microphoneBuffer = [];
    private byte[] _cueBuffer = [];

    public Pcm16MixerWaveProvider(
        BufferedWaveProvider microphone,
        BufferedWaveProvider cue)
    {
        if (!microphone.WaveFormat.Equals(cue.WaveFormat)
            || microphone.WaveFormat.Encoding != WaveFormatEncoding.Pcm
            || microphone.WaveFormat.BitsPerSample != 16)
        {
            throw new ArgumentException("Both inputs must use the same 16-bit PCM format.");
        }

        _microphone = microphone;
        _cue = cue;
        WaveFormat = microphone.WaveFormat;
    }

    public WaveFormat WaveFormat { get; }

    public int Read(byte[] buffer, int offset, int count)
    {
        EnsureCapacity(count);
        Array.Clear(_microphoneBuffer, 0, count);
        Array.Clear(_cueBuffer, 0, count);

        var microphoneBytes = _microphone.Read(_microphoneBuffer, 0, count);
        var cueBytes = _cue.Read(_cueBuffer, 0, count);
        var sampleBytes = Math.Max(microphoneBytes, cueBytes) & ~1;

        for (var index = 0; index < sampleBytes; index += 2)
        {
            var microphoneSample = index < microphoneBytes
                ? BitConverter.ToInt16(_microphoneBuffer, index)
                : (short)0;
            var cueSample = index < cueBytes
                ? BitConverter.ToInt16(_cueBuffer, index)
                : (short)0;
            var mixed = Math.Clamp(
                microphoneSample + cueSample,
                short.MinValue,
                short.MaxValue);
            buffer[offset + index] = (byte)(mixed & 0xff);
            buffer[offset + index + 1] = (byte)((mixed >> 8) & 0xff);
        }

        if (sampleBytes < count)
        {
            Array.Clear(buffer, offset + sampleBytes, count - sampleBytes);
        }

        return count;
    }

    private void EnsureCapacity(int count)
    {
        if (_microphoneBuffer.Length < count)
        {
            _microphoneBuffer = new byte[count];
        }

        if (_cueBuffer.Length < count)
        {
            _cueBuffer = new byte[count];
        }
    }
}

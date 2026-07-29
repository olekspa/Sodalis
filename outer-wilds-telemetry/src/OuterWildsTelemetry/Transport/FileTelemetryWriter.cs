using System.Text;
using OuterWildsTelemetry.State;

namespace OuterWildsTelemetry.Transport;

internal sealed class FileTelemetryWriter
{
    private const long MaximumEventLogBytes = 2 * 1024 * 1024;
    private readonly string _directory;
    private readonly string _currentStatePath;
    private readonly string _currentProgressPath;
    private readonly string _eventsPath;

    public FileTelemetryWriter()
    {
        _directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OuterWildsTelemetry");
        _currentStatePath = Path.Combine(_directory, "current-state.json");
        _currentProgressPath = Path.Combine(_directory, "current-progress.json");
        _eventsPath = Path.Combine(_directory, "events.jsonl");
    }

    public void WriteSnapshot(GameStateSnapshot snapshot)
    {
        Directory.CreateDirectory(_directory);
        var temporary = _currentStatePath + ".tmp";
        File.WriteAllText(
            temporary,
            TelemetryJson.Serialize("snapshot", snapshot),
            new UTF8Encoding(false));
        if (File.Exists(_currentStatePath))
            File.Replace(temporary, _currentStatePath, null);
        else
            File.Move(temporary, _currentStatePath);
    }

    public void WriteProgress(PlayerProgressSnapshot snapshot)
    {
        Directory.CreateDirectory(_directory);
        var temporary = _currentProgressPath + ".tmp";
        File.WriteAllText(
            temporary,
            TelemetryJson.Serialize("progress", snapshot),
            new UTF8Encoding(false));
        if (File.Exists(_currentProgressPath))
            File.Replace(temporary, _currentProgressPath, null);
        else
            File.Move(temporary, _currentProgressPath);
    }

    public void AppendEvent(TelemetryEvent telemetryEvent)
    {
        Directory.CreateDirectory(_directory);
        RotateEventLogIfNeeded();
        File.AppendAllText(
            _eventsPath,
            TelemetryJson.Serialize("event", telemetryEvent) + Environment.NewLine,
            new UTF8Encoding(false));
    }

    private void RotateEventLogIfNeeded()
    {
        if (!File.Exists(_eventsPath)
            || new FileInfo(_eventsPath).Length < MaximumEventLogBytes)
        {
            return;
        }

        var priorPath = _eventsPath + ".1";
        if (File.Exists(priorPath))
            File.Delete(priorPath);
        File.Move(_eventsPath, priorPath);
    }
}

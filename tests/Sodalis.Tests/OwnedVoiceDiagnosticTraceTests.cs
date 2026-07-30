using System.Text.Json;
using Sodalis.Configuration;
using Sodalis.Diagnostics;

namespace Sodalis.Tests;

public sealed class OwnedVoiceDiagnosticTraceTests
{
    [Fact]
    public void DisabledTraceWritesNothing()
    {
        var dataDirectory = CreateDataDirectory();
        try
        {
            var paths = new AppPaths(
                AppContext.BaseDirectory,
                dataDirectory);
            var trace = new OwnedVoiceDiagnosticTrace(
                paths.LogDirectory,
                enabled: false,
                new AppLog(paths, "trace-test"));

            trace.Start("session", "voice", "grounded");
            trace.Record("traveler.transcript-committed", new { text = "secret" });
            trace.Stop();

            Assert.Null(trace.Path);
            Assert.Empty(
                Directory.GetFiles(
                    paths.LogDirectory,
                    "owned-voice-debug-*.jsonl"));
        }
        finally
        {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public void EnabledTraceWritesFullTranscriptAndTelemetryAsJsonl()
    {
        var dataDirectory = CreateDataDirectory();
        try
        {
            var paths = new AppPaths(
                AppContext.BaseDirectory,
                dataDirectory);
            var trace = new OwnedVoiceDiagnosticTrace(
                paths.LogDirectory,
                enabled: true,
                new AppLog(paths, "trace-test"));

            trace.Start("session", "voice", "grounded");
            var path = Assert.IsType<string>(trace.Path);
            trace.Record(
                "grounded.request",
                new
                {
                    transcript = "where am I",
                    telemetry = "Location: Timber Hearth",
                });
            trace.Stop();

            var lines = File.ReadAllLines(path);
            Assert.Equal(3, lines.Length);
            using var request = JsonDocument.Parse(lines[1]);
            Assert.Equal(
                "grounded.request",
                request.RootElement.GetProperty("kind").GetString());
            Assert.Equal(
                "where am I",
                request.RootElement
                    .GetProperty("content")
                    .GetProperty("transcript")
                    .GetString());
            Assert.Equal(
                "Location: Timber Hearth",
                request.RootElement
                    .GetProperty("content")
                    .GetProperty("telemetry")
                    .GetString());
        }
        finally
        {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    private static string CreateDataDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "Sodalis.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}

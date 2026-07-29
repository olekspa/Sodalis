using System.Drawing;
using System.Text.Json;
using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Models;
using Sodalis.Personality;
using Sodalis.Storage;

namespace Sodalis.Tests;

public sealed class OwnedVoiceImprovementTests
{
    [Fact]
    public void RuntimeCompatibleImageDetailIsUsedForEveryVisualTurn()
    {
        Assert.Equal("high", VisualImageDetailSelector.ForAutomaticTurn());
        Assert.Equal(
            "high",
            VisualImageDetailSelector.ForAutomaticTurn(sceneConfidence: 0.2));
        Assert.Equal(
            "high",
            VisualImageDetailSelector.ForAutomaticTurn(sceneConfidence: 0.6));
        Assert.Equal("high", VisualImageDetailSelector.ForStartupTurn());
        Assert.Equal(
            "high",
            VisualImageDetailSelector.ForTravelerRequest("look at this"));
    }

    [Fact]
    public void ActiveConversationRequiresLongerQuietWindow()
    {
        var tracker = new ConversationActivityTracker();
        var now = DateTimeOffset.UtcNow;
        tracker.RecordTravelerUtterance(now - TimeSpan.FromSeconds(20));
        tracker.RecordTravelerUtterance(now - TimeSpan.FromSeconds(10));

        Assert.Equal(
            TimeSpan.FromMilliseconds(1500),
            tracker.GetRequiredQuiet(
                now,
                TimeSpan.FromMilliseconds(1500),
                TimeSpan.FromMilliseconds(3000),
                TimeSpan.FromSeconds(45),
                3));

        tracker.RecordTravelerUtterance(now - TimeSpan.FromSeconds(2));

        Assert.Equal(
            TimeSpan.FromMilliseconds(3000),
            tracker.GetRequiredQuiet(
                now,
                TimeSpan.FromMilliseconds(1500),
                TimeSpan.FromMilliseconds(3000),
                TimeSpan.FromSeconds(45),
                3));
    }

    [Theory]
    [InlineData("What am I looking at?", "high")]
    [InlineData("Can you read this sign?", "high")]
    [InlineData("Identify this glyph on the mural.", "high")]
    [InlineData("Let's investigate.", "high")]
    public void VisualDetailIsReservedForFineEvidence(
        string transcript,
        string expected)
    {
        Assert.Equal(
            expected,
            VisualImageDetailSelector.ForTravelerRequest(transcript));
    }

    [Fact]
    public async Task SessionSummaryContainsOnlyAggregateDiagnostics()
    {
        var directory = CreateDataDirectory();
        try
        {
            var paths = new AppPaths(AppContext.BaseDirectory, directory);
            var telemetry = new OwnedVoiceSessionTelemetry();
            var started = DateTimeOffset.UtcNow - TimeSpan.FromMinutes(2);
            telemetry.Start("voice-thread", "grounded-thread", started);
            telemetry.RecordRealtimeTravelerTurn();
            telemetry.RecordExplicitVisualRequest();
            telemetry.RecordInvestigationRequest();
            telemetry.RecordAutomaticStarted();
            telemetry.RecordAutomaticPreempted();
            telemetry.RecordGroundedLatency(
                "traveler visual",
                TimeSpan.FromMilliseconds(4200));
            telemetry.RecordGroundedStage(
                "traveler visual",
                "speech-handoff",
                TimeSpan.FromMilliseconds(180));
            telemetry.RecordStyleCorrection();
            telemetry.RecordLocalBargeInGranted();
            telemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "transcript.revision-merged",
                    UtteranceId: "safe-correlation-id",
                    Reason: "safe-hash"));
            telemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "generation.started",
                    GenerationId: "safe-generation-id",
                    PromptCharacters: 51840,
                    ImageWidth: 1600,
                    ImageHeight: 1254,
                    ImageBytes: 245760));
            var quality = new MicaSessionQualityMetrics().GetSnapshot();
            var summary = telemetry.Complete(quality, DateTimeOffset.UtcNow);
            var store = new OwnedVoiceSessionSummaryStore(
                paths,
                new AppSettings());

            var path = await store.WriteAsync(summary);
            var json = await File.ReadAllTextAsync(path);
            using var document = JsonDocument.Parse(json);

            Assert.Equal(
                1,
                document.RootElement
                    .GetProperty("realtimeTravelerTurns")
                    .GetInt32());
            Assert.Equal(
                1,
                document.RootElement
                    .GetProperty("automaticTurnsPreempted")
                    .GetInt32());
            Assert.Equal(
                1,
                document.RootElement
                    .GetProperty("investigationRequests")
                    .GetInt32());
            Assert.True(
                document.RootElement
                    .GetProperty("groundedLatencies")
                    .TryGetProperty("traveler visual", out _));
            Assert.True(
                document.RootElement
                    .GetProperty("groundedStageLatencies")
                    .TryGetProperty(
                        "traveler visual/speech-handoff",
                        out _));
            Assert.Equal(
                4,
                document.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(
                1,
                document.RootElement
                    .GetProperty("localBargeInGrants")
                    .GetInt32());
            Assert.Contains("safe-correlation-id", json, StringComparison.Ordinal);
            var generationStarted = document.RootElement
                .GetProperty("lifecycleEvents")
                .EnumerateArray()
                .Single(item => item.GetProperty("event").GetString()
                    == "generation.started");
            Assert.Equal(
                51840,
                generationStarted.GetProperty("promptCharacters").GetInt32());
            Assert.Equal(
                1600,
                generationStarted.GetProperty("imageWidth").GetInt32());
            Assert.Equal(
                1254,
                generationStarted.GetProperty("imageHeight").GetInt32());
            Assert.Equal(
                245760,
                generationStarted.GetProperty("imageBytes").GetInt64());
            Assert.DoesNotContain(
                "a raw traveler sentence",
                json,
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DeliveredVisualEvidenceSurvivesTheOrdinaryRingBuffer()
    {
        var directory = CreateDataDirectory();
        try
        {
            var paths = new AppPaths(AppContext.BaseDirectory, directory);
            var settings = new AppSettings
            {
                RingBufferSize = 2,
                DeliveredFrameRetentionCount = 8,
            };
            var store = new FrameStore(paths, settings);
            StoredFrame? first = null;
            for (var index = 0; index < 4; index++)
            {
                using var bitmap = new Bitmap(64, 64);
                using var graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.FromArgb(30 + index, 60, 90));
                using var capture = new CapturedFrame(
                    (Bitmap)bitmap.Clone(),
                    DateTimeOffset.UtcNow.AddMilliseconds(index),
                    1,
                    "Outer Wilds",
                    "test");
                var frame = store.Save(
                    capture,
                    0.8,
                    isBlack: false,
                    $"frame-{index}");
                if (index == 0)
                {
                    first = frame;
                    var evidence = store.PreserveDelivered(
                        frame,
                        "session",
                        "turn",
                        "traveler visual");
                    Assert.NotNull(evidence);
                }
            }

            Assert.NotNull(first);
            Assert.Equal(
                settings.RingBufferSize,
                Directory.EnumerateFiles(paths.FrameDirectory, "*.jpg").Count());
            Assert.Single(
                Directory.EnumerateFiles(
                    paths.DeliveredFrameDirectory,
                    "*.jpg"));
            Assert.Single(
                Directory.EnumerateFiles(
                    paths.DeliveredFrameDirectory,
                    "*.json"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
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

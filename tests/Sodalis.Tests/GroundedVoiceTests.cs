using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class GroundedVoiceTests
{
    [Theory]
    [InlineData("Give me a deep dive on the Nomai.")]
    [InlineData("Explain this in detail.")]
    [InlineData("Tell me the whole story.")]
    [InlineData("Keep talking about the gravity cannon.")]
    public void ExplicitDeepLorePhrasesUseGroundedGeneration(string transcript)
    {
        Assert.True(DeepLoreRequestDetector.IsRequest(transcript));
    }

    [Theory]
    [InlineData("Who is Slate?")]
    [InlineData("What does this machine do?")]
    [InlineData("Tell me about Timber Hearth.")]
    [InlineData("Why is gravity weaker here?")]
    public void OrdinaryLoreQuestionsRemainRealtime(string transcript)
    {
        Assert.False(DeepLoreRequestDetector.IsRequest(transcript));
    }

    [Fact]
    public async Task ResponseTrackerWaitsForLateAgentMessageAfterTurnCompletion()
    {
        var tracker = new GroundedTurnResponseTracker();
        tracker.Begin("turn-a");
        tracker.MarkCompleted("turn-a");

        var pending = tracker.WaitForResponseAsync(
            "turn-a",
            TimeSpan.FromSeconds(1),
            CancellationToken.None);
        Assert.False(pending.IsCompleted);

        Assert.True(tracker.RecordResponse("turn-a", "Fresh grounded response."));
        Assert.Equal("Fresh grounded response.", await pending);
    }

    [Fact]
    public async Task ResponseTrackerKeepsConcurrentTurnResponsesSeparated()
    {
        var tracker = new GroundedTurnResponseTracker();
        tracker.Begin("turn-a");
        tracker.Begin("turn-b");
        tracker.RecordResponse("turn-b", "Second");
        tracker.RecordResponse("turn-a", "First");
        tracker.MarkCompleted("turn-a");
        tracker.MarkCompleted("turn-b");

        var first = await tracker.WaitForResponseAsync(
            "turn-a",
            TimeSpan.FromSeconds(1),
            CancellationToken.None);
        var second = await tracker.WaitForResponseAsync(
            "turn-b",
            TimeSpan.FromSeconds(1),
            CancellationToken.None);

        Assert.Equal("First", first);
        Assert.Equal("Second", second);
    }

    [Fact]
    public void ResponseTrackerDoesNotRelayClientManagedTurns()
    {
        var tracker = new GroundedTurnResponseTracker();
        tracker.Begin("grounded-turn");
        tracker.MarkClientManaged("grounded-turn");

        Assert.False(tracker.TryBeginDelegatedRelay("grounded-turn"));
    }

    [Fact]
    public void ResponseTrackerRelaysDelegatedTurnsOnlyOnce()
    {
        var tracker = new GroundedTurnResponseTracker();
        tracker.Begin("delegated-turn");

        Assert.True(tracker.TryBeginDelegatedRelay("delegated-turn"));
        Assert.False(tracker.TryBeginDelegatedRelay("delegated-turn"));
    }

    [Fact]
    public void ResponseTrackerCanUpgradeNotificationStartedTurnToClientManaged()
    {
        var tracker = new GroundedTurnResponseTracker();
        tracker.Begin("racing-turn");
        tracker.MarkClientManaged("racing-turn");

        Assert.False(tracker.TryBeginDelegatedRelay("racing-turn"));
    }

    [Fact]
    public async Task ResponseTrackerForgetCancelsWaitAndAllowsFreshTurnState()
    {
        var tracker = new GroundedTurnResponseTracker();
        tracker.Begin("orphaned-turn");
        var pending = tracker.WaitForResponseAsync(
            "orphaned-turn",
            TimeSpan.FromSeconds(1),
            CancellationToken.None);

        tracker.Forget("orphaned-turn");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await pending);
        tracker.Begin("orphaned-turn");
        tracker.MarkClientManaged("orphaned-turn");
        Assert.False(tracker.TryBeginDelegatedRelay("orphaned-turn"));
    }

    [Fact]
    public async Task ResponseTrackerCancellationRemovesOrphanedWait()
    {
        var tracker = new GroundedTurnResponseTracker();
        using var cancellation = new CancellationTokenSource();
        var pending = tracker.WaitForResponseAsync(
            "timed-out-turn",
            TimeSpan.FromSeconds(1),
            cancellation.Token);

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await pending);
        tracker.Begin("timed-out-turn");
        Assert.True(tracker.TryBeginDelegatedRelay("timed-out-turn"));
    }

    [Theory]
    [InlineData("What do you see right now?")]
    [InlineData("Look")]
    [InlineData("Hey, Mica, look.")]
    [InlineData("Okay, so look!")]
    [InlineData("Mica, look at this.")]
    [InlineData("Are you getting a fresh feed?")]
    [InlineData("Where am I right now?")]
    [InlineData("Can you see that structure?")]
    [InlineData("Read this sign for me.")]
    [InlineData("What am I looking at?")]
    [InlineData("Can you identify this symbol?")]
    [InlineData("How's the transmission? You getting good picture?")]
    [InlineData("Are you still seeing the game?")]
    [InlineData("Can you still have a picture?")]
    [InlineData("Is the video coming through?")]
    [InlineData("You getting a clear view?")]
    [InlineData("Look at the sun. What's happening?")]
    [InlineData("Look at Bramble.")]
    [InlineData("Look again.")]
    [InlineData("Look now.")]
    [InlineData("Check the feed.")]
    [InlineData("Why is the feed quiet?")]
    [InlineData("The feed glitched again.")]
    [InlineData("Who is this?")]
    [InlineData("Who's that?")]
    [InlineData("Who is this guy in front of me?")]
    [InlineData("What about this Hearthian?")]
    [InlineData("What about this guy? Who is this?")]
    public void OrdinaryVisualLanguageStaysOnTelemetryRealtimePath(
        string transcript)
    {
        Assert.Equal(
            VisualRequestMode.None,
            VisualRequestDetector.Classify(transcript));
        Assert.False(VisualRequestDetector.IsVisualRequest(transcript));
    }

    [Theory]
    [InlineData("Investigate.")]
    [InlineData("INVESTIGATE")]
    [InlineData("Investigate this.")]
    [InlineData("Let's investigate.")]
    [InlineData("We should investigate this mural.")]
    public void InvestigateIsTheOnlyDeepVisualTrigger(string transcript)
    {
        Assert.Equal(
            VisualRequestMode.Investigation,
            VisualRequestDetector.Classify(transcript));
        Assert.True(VisualRequestDetector.IsInvestigationRequest(transcript));
    }

    [Theory]
    [InlineData("invest a gate")]
    [InlineData("invest-a-gate")]
    [InlineData("Mica, invest a gate.")]
    public void LikelyStandaloneAsrVariantsStillReachInvestigation(
        string transcript)
    {
        Assert.Equal(
            VisualRequestMode.Investigation,
            VisualRequestDetector.Classify(transcript));
    }

    [Theory]
    [InlineData("inves")]
    [InlineData("invest")]
    [InlineData("please investi")]
    [InlineData("let's investigat")]
    [InlineData("Mica, invest a g")]
    [InlineData("Mica, invest a gate")]
    public void PartialInvestigationTranscriptsCanReserveTheVoiceFloor(
        string transcript)
    {
        Assert.True(
            VisualRequestDetector.IsPotentialInvestigationPrefix(transcript));
    }

    [Theory]
    [InlineData("investment")]
    [InlineData("investigation")]
    [InlineData("investigating")]
    [InlineData("interesting")]
    [InlineData("study this")]
    public void CompletedNonCommandWordsDoNotReserveInvestigation(
        string transcript)
    {
        Assert.False(
            VisualRequestDetector.IsPotentialInvestigationPrefix(transcript));
    }

    [Theory]
    [InlineData("Study this closely.")]
    [InlineData("Focus on this clue.")]
    [InlineData("Analyze this mechanism.")]
    [InlineData("Examine this carefully.")]
    [InlineData("Think hard about this.")]
    [InlineData("This investigation matters.")]
    [InlineData("We are investigating now.")]
    public void SynonymsAndRelatedFormsDoNotActivateInvestigationMode(
        string transcript)
    {
        Assert.NotEqual(
            VisualRequestMode.Investigation,
            VisualRequestDetector.Classify(transcript));
        Assert.False(VisualRequestDetector.IsInvestigationRequest(transcript));
    }

    [Fact]
    public void OrdinaryLookDoesNotRequestAScreenshot()
    {
        Assert.Equal(
            VisualRequestMode.None,
            VisualRequestDetector.Classify("Mica, look at this."));
    }

    [Theory]
    [InlineData("Tell me about the Nomai.")]
    [InlineData("That landing was terrible.")]
    [InlineData("What do you think happened here?")]
    [InlineData("I see what you mean.")]
    [InlineData("I can see that pattern now.")]
    [InlineData("Look, I think the left path is safer.")]
    [InlineData("I know what you mean; look at what I mean figuratively.")]
    public void VisualRequestDetectorDoesNotForceImagesForOrdinaryConversation(
        string transcript)
    {
        Assert.False(VisualRequestDetector.IsVisualRequest(transcript));
    }
}

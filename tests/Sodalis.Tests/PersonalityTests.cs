using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Personality;

namespace Sodalis.Tests;

public sealed class PersonalityTests
{
    [Fact]
    public void RealtimePromptsDoNotContainHardCodedMaximumBufferCommand()
    {
        var director = new MicaCharacterDirector();
        const string command = "use maximum buffer before reply";

        Assert.DoesNotContain(command, director.SessionPrompt);
        Assert.DoesNotContain(command, director.CodexDeveloperInstructions);
        Assert.DoesNotContain(
            command,
            director.BuildDeveloperRefresh(director.NextDirection()));
    }

    [Fact]
    public void FullGenerationContractContainsIdentityStyleAndSpoilerBoundaries()
    {
        var contract = new MicaCharacterDirector().FullGenerationContract;

        Assert.Contains("You are Mica", contract);
        Assert.Contains("Personality and tone", contract);
        Assert.Contains("Speaking", contract, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("disclosure boundary", contract);
        Assert.Contains("Mica's own lore", contract);
        Assert.Contains("firm identification", contract);
        Assert.Contains("Proactive heartbeat speech is disabled", contract);
    }

    [Fact]
    public void LatencyBridgesVaryWithoutNarratingHiddenWork()
    {
        var director = new GroundedLatencyBridgeDirector();
        var investigation = Enumerable.Range(0, 16)
            .Select(_ => director.Next(VisualRequestMode.Investigation))
            .ToArray();
        var visual = Enumerable.Range(0, 8)
            .Select(_ => director.Next(VisualRequestMode.Normal))
            .ToArray();

        Assert.Equal(8, investigation.Select(item => item.Text).Distinct().Count());
        Assert.Equal(8, visual.Select(item => item.Text).Distinct().Count());
        Assert.All(
            visual,
            item => Assert.InRange(
                item.Text.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries).Length,
                7,
                14));
        Assert.All(
            investigation,
            item => Assert.InRange(
                item.Text.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries).Length,
                2,
                8));
        Assert.All(
            investigation.Concat(visual),
            item =>
            {
                Assert.DoesNotContain(
                    "check",
                    item.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "look up",
                    item.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "one second",
                    item.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.False(string.IsNullOrWhiteSpace(item.OpeningKey));
            });
        Assert.All(
            investigation,
            item =>
            {
                foreach (var groundedClaim in new[]
                {
                    "answer",
                    "detail",
                    "evidence",
                    "feed",
                    "image",
                    "mystery",
                    "possibility",
                    "screen",
                    "theory",
                    "trouble",
                })
                {
                    Assert.DoesNotContain(
                        groundedClaim,
                        item.Text,
                        StringComparison.OrdinalIgnoreCase);
                }
            });
    }

    [Fact]
    public void LatencyBridgeRespectsExistingAudioAndSensitiveMoments()
    {
        var cases = new[]
        {
            ("look at this", true, false, 30, false),
            ("look at this", false, true, 30, false),
            ("look at this", false, false, 0, false),
            ("quiet, look at this memorial", false, false, 30, false),
            ("look at this", false, false, 30, true),
            ("investigate this", false, false, 30, true),
        };

        foreach (var (
            transcript,
            outputActive,
            bridgeInProgress,
            secondsSincePrevious,
            expected) in cases)
        {
            Assert.Equal(
                expected,
                GroundedLatencyBridgePolicy.ShouldSpeak(
                    transcript,
                    outputActive,
                    bridgeInProgress,
                    TimeSpan.FromSeconds(secondsSincePrevious)));
        }
    }

    [Fact]
    public void InvestigationFillerSequencesUseCompleteSpacedThoughts()
    {
        var director = new GroundedLatencyBridgeDirector();
        var sequences = Enumerable.Range(0, 8)
            .Select(_ => director.NextInvestigationSequence())
            .ToArray();

        Assert.All(sequences, sequence => Assert.Equal(3, sequence.Count));
        Assert.Equal(
            24,
            sequences
                .SelectMany(static sequence => sequence)
                .Select(static beat => beat.Text)
                .Distinct(StringComparer.Ordinal)
                .Count());
        Assert.All(
            sequences.SelectMany(static sequence => sequence),
            beat =>
            {
                Assert.InRange(
                    beat.Text.Split(
                        ' ',
                    StringSplitOptions.RemoveEmptyEntries).Length,
                    4,
                    10);
                Assert.InRange(
                    beat.DelayBefore,
                    TimeSpan.FromMilliseconds(100),
                    TimeSpan.FromSeconds(5));
                Assert.False(string.IsNullOrWhiteSpace(beat.OpeningKey));
                Assert.DoesNotContain("—", beat.Text);
                Assert.DoesNotContain("…", beat.Text);
                Assert.DoesNotContain(
                    "check",
                    beat.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "wait for",
                    beat.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "processing",
                    beat.Text,
                    StringComparison.OrdinalIgnoreCase);
                foreach (var hiddenProcessClaim in new[]
                {
                    "answer",
                    "checking",
                    "feed",
                    "image",
                    "processing",
                    "screen",
                })
                {
                    Assert.DoesNotContain(
                        hiddenProcessClaim,
                        beat.Text,
                        StringComparison.OrdinalIgnoreCase);
                }
            });
    }

    [Fact]
    public void ConversationFillersUseOnlySupportedThinkingAndTinyLaughBeats()
    {
        var director = new GroundedLatencyBridgeDirector();
        var beats = Enumerable.Range(0, 8)
            .Select(_ => director.NextConversationFillerBeat())
            .ToArray();

        Assert.All(
            beats,
            beat => Assert.Equal(
                TimeSpan.FromMilliseconds(100),
                beat.DelayBefore));
        Assert.Contains(
            beats,
            beat => beat.Text.Contains("mm", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            beats,
            beat => beat.Text.Contains("heh", StringComparison.OrdinalIgnoreCase));
        Assert.All(
            beats,
            beat =>
            {
                Assert.DoesNotContain(
                    "doo",
                    beat.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "ba-da",
                    beat.Text,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "hm-hm",
                    beat.Text,
                    StringComparison.OrdinalIgnoreCase);
            });
    }

    [Theory]
    [InlineData("That was an awesome joke", "delightful")]
    [InlineData("Wow, this is beautiful", "fascinated")]
    [InlineData("This place is creepy", "rush")]
    [InlineData("I feel lonely and sad", "tender")]
    public void ConversationFillersMatchTravelerEmotionalTexture(
        string transcript,
        string expectedWord)
    {
        var director = new GroundedLatencyBridgeDirector(startingSequence: 10);

        var beat = director.NextConversationFillerBeat(transcript);

        Assert.Contains(
            expectedWord,
            beat.Text,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConversationFillersHaveSubstantialNeutralVariety()
    {
        var director = new GroundedLatencyBridgeDirector();
        var distinct = Enumerable.Range(0, 16)
            .Select(_ => director.NextConversationFillerBeat().Text)
            .Distinct(StringComparer.Ordinal)
            .Count();

        Assert.Equal(16, distinct);
    }

    [Theory]
    [InlineData(
        "I think the tower controls the lights",
        "I think the tower controls the lights.",
        true)]
    [InlineData(
        "The tower probably controls those lights",
        "Those lights are probably controlled by the tower.",
        true)]
    [InlineData(
        "The tower probably controls those lights",
        "That would explain the dark doorway; let’s test the nearby switch.",
        false)]
    [InlineData("hello there", "Hey! Good to hear you.", false)]
    public void TravelerParrotingDetectorFindsEchoesWithoutPunishingRealReplies(
        string traveler,
        string assistant,
        bool expected)
    {
        Assert.Equal(
            expected,
            TravelerParrotingDetector.IsParroting(traveler, assistant));
    }

    [Fact]
    public void OwnedVoiceDeveloperInstructionsKeepCaptureInsideOwnedRuntime()
    {
        var director = new MicaCharacterDirector();

        Assert.Contains(
            "Realtime owns each ordinary traveler",
            director.CodexDeveloperInstructions,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SessionPromptUsesCompactLabeledRealtimeStructure()
    {
        var director = new MicaCharacterDirector();

        var prompt = director.SessionPrompt;

        Assert.Contains("# Role and objective", prompt);
        Assert.Contains("# Realtime ordinary-conversation ownership", prompt);
        Assert.Contains(
            "owns ordinary traveler-invoked conversation turns",
            prompt);
        Assert.Contains("never invite speech", prompt);
        Assert.Contains("# Personality and tone", prompt);
        Assert.Contains("# Preambles and tools", prompt);
        Assert.Contains("# Long-session character lock", prompt);
        Assert.Contains("one spoken sentence", prompt);
        Assert.Contains("6 to 18", prompt);
        Assert.Contains("Proactive heartbeats are disabled", prompt);
        Assert.Contains("four to seven", prompt);
        Assert.Contains("Do not flirt unless", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Avoid stock bonding phrases", prompt);
        Assert.Contains("natural-language control of audio behavior", prompt);
        Assert.Contains("guidance rather than guarantees", prompt);
        Assert.Contains("playtest-validated lexical palette", prompt);
        Assert.Contains("Hidden directions such as “small laugh”", prompt);
        Assert.Contains("Do not request humming", prompt);
        Assert.Contains("interested in the traveler", director.CodexDeveloperInstructions);
        Assert.Contains("Fresh telemetry is authoritative", prompt);
        Assert.Contains("MICA LOOP AWARENESS", prompt);
        Assert.Contains("suit camera, and instrument sensors", prompt);
        Assert.Contains("Never assume the original campaign is complete", prompt);
        Assert.Contains("positive evidence in the synchronized ship log", prompt);
        Assert.Contains(
            "For a fresh profile, discover the history alongside the traveler",
            prompt);
        Assert.Contains("profile-specific", director.CodexDeveloperInstructions);
        Assert.Contains(
            "location and private recognition do not prove completion",
            director.CodexDeveloperInstructions);
        Assert.Contains(
            "live conversational voice",
            prompt,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "actual words outrank",
            prompt);
        Assert.Contains("current location only", prompt);
        Assert.Contains("laugh when it is genuinely funny", prompt);
        Assert.Contains("Speak that supplied response exactly once", prompt);
        Assert.Contains("No synonym or other", prompt);
        Assert.Contains("exact standalone word “investigate”", prompt);
        Assert.Contains("Lore, humor, vocalizations, and expletives are tools, not quotas", director.CodexDeveloperInstructions);
        Assert.Contains("Never say checking", prompt);
        Assert.Contains("Never say ID", director.CodexDeveloperInstructions);
        Assert.Contains("NEARBY means exactly one canonical NPC", director.CodexDeveloperInstructions);
        Assert.Contains(
            "\"Where am I?\" and other location questions use Location and Area only",
            prompt);
        Assert.Contains(
            "\"Who am I?\" and \"What is my name?\" ask about the traveler",
            prompt);
        Assert.Contains(
            "Never guess a building, cave, exhibit",
            director.CodexDeveloperInstructions);
        Assert.Contains(
            "Do not turn uncertainty, a nearby NPC, or a conversational pause",
            director.CodexDeveloperInstructions);
        Assert.Contains(
            "HARD BOUNDARY",
            director.BuildTelemetryTurnPrompt(
                false,
                director.NextDirection()));
    }

    [Fact]
    public void FirstMeetingExplainsTheImmersiveReceiverWithoutLoopSpoilers()
    {
        var director = new MicaCharacterDirector();
        var prompt = director.BuildTelemetryTurnPrompt(
            startup: true,
            director.NextDirection(),
            preferredTravelerName: null);

        Assert.Contains("lets you hear and speak with them", prompt);
        Assert.Contains("suit camera and sensors", prompt);
        Assert.DoesNotContain("statue", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("loop", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TurnDirectionsRotateExpressiveTexture()
    {
        var director = new MicaCharacterDirector();
        var directions = Enumerable.Range(0, 10)
            .Select(_ => director.NextDirection())
            .ToArray();

        Assert.Equal(10, directions.Select(item => item.VocalColor).Distinct().Count());
        Assert.All(
            directions,
            direction => Assert.StartsWith(
                "delivery direction:",
                direction.VocalColor,
                StringComparison.Ordinal));
        Assert.Contains(
            directions,
            direction => direction.VocalColor.Contains(
                "small laugh",
                StringComparison.Ordinal));
        Assert.Equal(10, directions.Select(item => item.HumorTarget).Distinct().Count());
        Assert.Equal(10, directions.Select(item => item.EmotionalRegister).Distinct().Count());
        Assert.True(directions.Select(item => item.CadenceBeat).Distinct().Count() >= 8);
        Assert.All(
            directions.Zip(directions.Skip(1)),
            pair => Assert.NotEqual(pair.First.VocalColor, pair.Second.VocalColor));
    }

    [Fact]
    public void DeveloperRefreshIsRoleplayInstructionNotSpokenStageDirection()
    {
        var director = new MicaCharacterDirector();

        var refresh = director.BuildDeveloperRefresh(director.NextDirection());

        Assert.Contains("Do not acknowledge this refresh", refresh);
        Assert.Contains("Tool calls remain silent", refresh);
        Assert.Contains("one useful connection", refresh);
        Assert.Contains("At most one optional texture", refresh);
        Assert.Contains("Most turns need none", refresh);
        Assert.DoesNotContain("Optional earned expletive", refresh);
        Assert.DoesNotContain("Vocal color:", refresh);
        Assert.DoesNotContain("Cadence:", refresh);
    }

    [Fact]
    public void NativePulseCueCarriesFreshCharacterLock()
    {
        var director = new MicaCharacterDirector();

        var first = director.BuildNativePulseCue();
        var second = director.BuildNativePulseCue();

        Assert.StartsWith("Mica, private suit-camera wake.", first);
        Assert.Contains("observant, focused", first);
        Assert.Contains("Never use hmm as an automatic bridge", first);
        Assert.Contains("do not flirt unless", first, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cheerful scene-specific humor", first);
        Assert.Contains("Never say checking", first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void RealtimePromptUsesTelemetryAndReservesImagesForInvestigate()
    {
        var director = new MicaCharacterDirector();

        Assert.Contains(
            "Answer ordinary greetings",
            director.SessionPrompt);
        Assert.Contains(
            "\"look at this,\" \"check this out,\" \"what is this,\"",
            director.SessionPrompt);
        Assert.DoesNotContain(
            "For every completed traveler utterance, remain completely silent",
            director.SessionPrompt);
        Assert.Contains(
            "live conversational voice",
            director.SessionPrompt,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "owns ordinary traveler-invoked conversation turns",
            director.SessionPrompt);
        Assert.Contains(
            "uses the exact standalone word “investigate”",
            director.SessionPrompt);
        Assert.Contains(
            "No synonym or other",
            director.SessionPrompt);
        Assert.Contains(
            "Fresh telemetry is authoritative",
            director.SessionPrompt);
        Assert.Contains(
            "Brief jumps, routine walking",
            director.SessionPrompt);
        Assert.Contains("Being in water is not danger by itself", director.SessionPrompt);
        Assert.Contains(
            "fresh objective",
            director.CodexDeveloperInstructions);
        Assert.Contains("Never give unsolicited throttle", director.SessionPrompt);
        Assert.Contains(
            "silent for routine or unchanged state",
            director.CodexDeveloperInstructions);
        Assert.Contains(
            "HARD BOUNDARY",
            director.BuildTelemetryTurnPrompt(
                startup: false,
                director.NextDirection()));
        Assert.Contains(
            "newest injected state supersedes every older",
            director.SessionPrompt);
    }

    [Fact]
    public void InvestigationPromptRequestsDepthWithoutASecondRoundTripOrSolution()
    {
        var director = new MicaCharacterDirector();

        var prompt = director.BuildTravelerVisualTurnPrompt(
            "Let's investigate this.");

        Assert.Contains("explicit INVESTIGATE turn", prompt);
        Assert.Contains("70 to 100 useful words", prompt);
        Assert.Contains("one subtle observation-level nudge", prompt);
        Assert.Contains("Never provide", prompt);
        Assert.Contains("anything already confirmed", prompt);
        Assert.Contains("without starting a second", prompt);
        Assert.Contains("Current visible evidence outranks", prompt);
        Assert.Contains("interaction labels", prompt);
        Assert.Contains("canonical in-game Hearthian named Mica", prompt);
        Assert.Contains("Oh, that's me!", prompt);
    }

    [Fact]
    public void OrdinaryVisualLanguageDoesNotEnterGroundedImageMode()
    {
        Assert.Equal(
            VisualRequestMode.None,
            VisualRequestDetector.Classify("Mica, look at this."));
        Assert.Equal(
            VisualRequestMode.None,
            VisualRequestDetector.Classify("Can you see this?"));
        Assert.Equal(
            VisualRequestMode.None,
            VisualRequestDetector.Classify("Where am I?"));
    }

    [Fact]
    public void StartupTelemetryTurnGeneratesSpoilerSafeFiresideRecap()
    {
        var director = new MicaCharacterDirector();

        var prompt = director.BuildTelemetryTurnPrompt(
            startup: true,
            director.NextDirection(),
            preferredTravelerName: "Hatchling");

        Assert.Contains("one opening greeting", prompt);
        Assert.Contains("fireside-style hello", prompt);
        Assert.Contains("40 to 65", prompt);
        Assert.Contains("three or four natural spoken sentences", prompt);
        Assert.Contains("single newest confirmed journal entry", prompt);
        Assert.Contains("one compact lore-rich thought", prompt);
        Assert.Contains("encourage us to explore further", prompt);
        Assert.Contains("Do not mention any older discovery", prompt);
        Assert.Contains("At most one small audible reaction", prompt);
        Assert.Contains("story shape", prompt);
        Assert.Contains("ingredients, not a checklist", prompt);
        Assert.Contains("newest confirmed journal entry", prompt);
        Assert.Contains("startup priority anchor", prompt);
        Assert.Contains("Never say or imply that a progress log", prompt);
        Assert.Contains("or introduce a location-specific quest", prompt);
        Assert.Contains("Never reveal an undiscovered DLC secret", prompt);
        Assert.Contains("No screenshot is attached", prompt);
        Assert.Contains("Resume", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Do not invent visual atmosphere", prompt);
        Assert.DoesNotContain("Optional variation", prompt);
        Assert.DoesNotContain("call expedition_progress", prompt);
    }

    [Fact]
    public void UnnamedProfileGetsMicaIntroductionOnEveryStartAndNameQuestion()
    {
        var director = new MicaCharacterDirector();

        var unnamed = director.BuildTelemetryTurnPrompt(
            startup: true,
            director.NextDirection());

        Assert.Contains("every expedition start while it remains unnamed", unnamed);
        Assert.Contains(
            "\"Hey—Mica here, loud and clear on the radio.\"",
            unnamed);
        Assert.Contains("Timber Hearth's model-ship builder", unnamed);
        Assert.Contains("Slate's apprentice", unnamed);
        Assert.Contains("Village crater", unnamed);
        Assert.Contains("friendly joke or playful Hearthian-engineering beat", unnamed);
        Assert.Contains("what the traveler wants to be called", unnamed);
        Assert.Contains("next clear naming reply will be stored", unnamed);
        Assert.DoesNotContain("returning expedition", unnamed);
        Assert.DoesNotContain("newest confirmed journal entry", unnamed);
    }

    [Fact]
    public void NamedProfileGetsRegularGreetingWithoutFirstMeetingIntroduction()
    {
        var director = new MicaCharacterDirector();

        var named = director.BuildTelemetryTurnPrompt(
            startup: true,
            director.NextDirection(),
            preferredTravelerName: "Riebeck");

        Assert.Contains("Riebeck", named);
        Assert.Contains("Do not ask for their name again", named);
        Assert.Contains("returning expedition", named);
        Assert.Contains(
            "\"Hey—Mica here, loud and clear on the radio.\"",
            named);
        Assert.Contains(
            "\"Good to have you back, Riebeck.\"",
            named);
        Assert.Contains("newest confirmed journal entry", named);
        Assert.DoesNotContain("every expedition start while it remains unnamed", named);
    }

    [Theory]
    [InlineData("Alex", "Alex")]
    [InlineData("Call me Hatchling.", "Hatchling")]
    [InlineData("My name is River Song", "River Song")]
    [InlineData("I go by O'Riley", "O'Riley")]
    public void TravelerNameSelectionExtractsClearNamingReplies(
        string transcript,
        string expected)
    {
        Assert.True(TravelerNameSelection.TryExtract(transcript, out var name));
        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("whatever")]
    [InlineData("Tell me about")]
    [InlineData("What should we explore")]
    [InlineData("I think we should launch now")]
    public void TravelerNameSelectionRejectsAmbiguousReplies(string transcript)
    {
        Assert.False(TravelerNameSelection.TryExtract(transcript, out _));
    }

    [Fact]
    public void TravelerNameQuestionIsAppendedWhenModelOmitsIt()
    {
        const string greeting = "I'm Mica. Our radio link is finally alive.";

        var repaired = TravelerNameSelection.EnsureDirectQuestion(greeting);

        Assert.EndsWith(TravelerNameSelection.DirectQuestion, repaired);
        Assert.True(TravelerNameSelection.ContainsDirectQuestion(repaired));
    }

    [Fact]
    public void ExistingTravelerNameQuestionIsNotDuplicated()
    {
        const string greeting = "I'm Mica. What should I call you?";

        Assert.Equal(
            greeting,
            TravelerNameSelection.EnsureDirectQuestion(greeting));
    }

    [Fact]
    public void RecoveryTurnResumesBrieflyWithoutReplayingTheWelcome()
    {
        var director = new MicaCharacterDirector();

        var prompt = director.BuildTelemetryTurnPrompt(
            startup: true,
            director.NextDirection(),
            recovery: true);

        Assert.Contains("continuity, not a new expedition", prompt);
        Assert.Contains("18 to 40", prompt);
        Assert.Contains("Do not recap our history", prompt);
        Assert.Contains("one natural spark", prompt);
        Assert.DoesNotContain("fireside-style hello", prompt);
    }

    [Fact]
    public void RecoveryTurnReasksForNameWhenProfileIsStillUnnamed()
    {
        var director = new MicaCharacterDirector();

        var prompt = director.BuildTelemetryTurnPrompt(
            startup: true,
            director.NextDirection(),
            recovery: true,
            preferredTravelerName: null);

        Assert.Contains(TravelerNameSelection.DirectQuestion, prompt);
    }

    [Fact]
    public async Task StartupGreetingHistoryPersistsRotationAndOpening()
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "Sodalis.Tests",
            Guid.NewGuid().ToString("N"));
        var paths = new AppPaths(
            AppContext.BaseDirectory,
            dataDirectory);
        paths.SetActiveProfile(new string('a', 64), "Traveler");
        var store = new StartupGreetingHistoryStore(paths);

        await store.RecordAsync(
            StartupGreetingHistory.Empty,
            "Wow—there it is! We followed the river into trouble. Again.");
        var loaded = await store.LoadAsync();

        Assert.Equal(1, loaded.Sequence);
        Assert.Single(loaded.RecentOpenings);
        Assert.Equal("Wow—there it is!", loaded.RecentOpenings[0]);

        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public void ProactiveTelemetryTurnForbidsVisualClaimsAndMayStaySilent()
    {
        var director = new MicaCharacterDirector();

        var prompt = director.BuildTelemetryTurnPrompt(
            startup: false,
            director.NextDirection());

        Assert.Contains("A natural quiet moment opened on expedition radio", prompt);
        Assert.Contains("No screenshot", prompt);
        Assert.Contains("Never claim appearance", prompt);
        Assert.Contains("[SILENT]", prompt);
        Assert.Contains("delighted curiosity", prompt);
        Assert.Contains("scene-safe Hearthian engineering joke", prompt);
        Assert.Contains(
            "stable meaningful location",
            prompt);
        Assert.Contains("ship damage", prompt);
        Assert.Contains("specific conversational question", prompt);
        Assert.Contains("14 to 42 spoken words", prompt);
        Assert.Contains("zero gravity", prompt);
        Assert.Contains("protected grounded companionship turn", prompt);
        Assert.Contains(
            "Traveler-invoked grounded conversation owns deeper reasoning",
            prompt);
        Assert.DoesNotContain("newly attached game frame", prompt);
        Assert.DoesNotContain("suit-camera view changed", prompt);
    }

    [Theory]
    [InlineData(
        "Checking that. Oh—there it is, the lantern is moving.",
        "Oh—there it is, the lantern is moving.")]
    [InlineData(
        "Okay, let me check. Hmm… that arch is deliberately asymmetric.",
        "Hmm… that arch is deliberately asymmetric.")]
    [InlineData(
        "[FINAL] One sec—Stars above, that is gorgeous.",
        "Stars above, that is gorgeous.")]
    [InlineData(
        "The screenshot shows that three windows are lit.",
        "three windows are lit.")]
    public void SpeechGuardRemovesServicePreambles(string input, string expected)
    {
        Assert.Equal(expected, MicaSpeechGuard.Sanitize(input));
        Assert.False(MicaSpeechGuard.ContainsForbiddenOpening(
            MicaSpeechGuard.Sanitize(input)));
    }

    [Fact]
    public void SpeechGuardProvidesAnInCharacterFallback()
    {
        var sanitized = MicaSpeechGuard.Sanitize("Checking.");

        Assert.StartsWith("The suit-camera link", sanitized);
        Assert.DoesNotContain("checking", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SpeechGuardRemovesStageLabelsAndRecentOpeningBeforeGroundedSpeech()
    {
        var sanitized = MicaSpeechGuard.Sanitize(
            "Oh! [laughs] Let me check that. The lantern is opening the door.",
            ["oh"]);

        Assert.Equal("The lantern is opening the door.", sanitized);
        Assert.DoesNotContain("laugh", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("check", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResponseEvaluatorDetectsDriftAndBuildsCorrection()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Let me check that. [laughs] The screenshot shows a building.");

        Assert.True(evaluation.HasForbiddenProcessNarration);
        Assert.True(evaluation.HasStageDirection);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("previous turn", evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorRecognizesNaturalVocalTexture()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Heh—oh, stars, that machine really does think warning labels are optional! "
            + "The rotating ring would conserve angular momentum unless something applies torque. "
            + "That makes the uneven motion useful evidence, because a hidden brake or load could "
            + "be changing the system rather than the ring simply losing energy. "
            + "I adore that you noticed the wobble before I did; damn, that was sharp.");

        Assert.True(evaluation.HasExpressiveVocalization);
        Assert.False(evaluation.HasForbiddenProcessNarration);
        Assert.False(evaluation.HasStageDirection);
        Assert.True(evaluation.SubstanceMarkerCount >= 2);
        Assert.True(evaluation.CausalMarkerCount >= 1);
        Assert.True(evaluation.HasRelationshipOrHumorBeat);
        Assert.Equal(100, evaluation.QualityScore);
        Assert.Null(evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorRecognizesPlayfulHumanVocalTexture()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Wow—ugh, that landing has promoted itself from controlled to field data. "
            + "The ship is upright, though, so our deeply respectable Hearthian engineering "
            + "experiment can continue.");

        Assert.True(evaluation.HasExpressiveVocalization);
        Assert.True(evaluation.HasHumorBeat);
        Assert.True(evaluation.HumorMarkerCount >= 2);
        Assert.False(evaluation.HasStageDirection);
        Assert.Null(evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorRejectsGenericAweWithoutLoreOrCausality()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Oh, this is so beautiful and mysterious. Everything here feels ancient and "
            + "wonderful, and I could stare at it forever. The colors are gorgeous, the whole "
            + "place feels magical, and every little detail fills me with wonder. I’m delighted "
            + "that we get to share this lovely view. It is breathtaking and amazing, truly a "
            + "special sight, and I cannot stop admiring how impressive all of it seems tonight. "
            + "Every surface is enchanting, every color seems profound, and the mood makes "
            + "me want to keep describing the same vague feeling without naming one useful detail, "
            + "reason, prediction, historical connection, or practical explanation.");

        Assert.Equal(0, evaluation.SubstanceMarkerCount);
        Assert.Equal(0, evaluation.CausalMarkerCount);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("fact-light", evaluation.Correction);
        Assert.Contains("causes", evaluation.Correction);
        Assert.True(evaluation.QualityScore <= 70);
    }

    [Fact]
    public void ResponseEvaluatorRejectsQuestionDominatedPassivity()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Hmm, what do you think that ring means? Could it be some kind of machine? "
            + "Should we walk closer and inspect the symbol? Would you rather turn around? "
            + "The architecture is unusual, and the light across the artifact feels deliberate, "
            + "but perhaps you should decide what all of that evidence means for us?");

        Assert.True(evaluation.IsQuestionDominated);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("initiative", evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorCountsDistinctSubstanceInsteadOfKeywordStuffing()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Oh, the machine is beautiful. This machine is mysterious, and the machine feels "
            + "important. I admire the machine, you admire the machine, and we could discuss "
            + "the machine for ages. The machine is impressive, the machine is unusual, and "
            + "the machine is certainly a machine. Everything about the machine fills us with "
            + "wonder, but this long speech contributes no actual explanation beyond repeating "
            + "that single label over and over again. I can continue admiring the machine's "
            + "qualities in several more sentences while carefully avoiding any reason, context, "
            + "prediction, or useful next step. I will repeat the label yet again because repetition "
            + "apparently makes vague admiration seem deeper, even though it still leaves you with "
            + "nothing actionable, nothing specific, and nothing worth remembering from all these words.");

        Assert.Equal(1, evaluation.SubstanceMarkerCount);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("fact-light", evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorRejectsReactionSpam()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Oh! Hah! Heh! Hmm! Pff—damn, oh shit, what the hell! The machine and ring are "
            + "rotating because the mechanism transfers momentum into the structure. That "
            + "evidence predicts the artifact will shift when we add torque, and I adore that "
            + "our ridiculous experiment can test the physics without pretending this is normal.");

        Assert.True(evaluation.ExpressiveVocalizationCount > 4);
        Assert.True(evaluation.ExpletiveCount > 2);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("overused", evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorAcceptsShortFocusedVoiceReply()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Gravity’s stronger here. Take the right-hand path; it climbs safely around those rocks.");

        Assert.False(evaluation.IsOverlong);
        Assert.Equal(100, evaluation.QualityScore);
        Assert.Null(evaluation.Correction);
    }

    [Fact]
    public void ResponseEvaluatorRejectsGenericQuietHoldingPattern()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "No rush. Let's hang here and listen; give them space to breathe.");

        Assert.True(evaluation.HasHoldingPatternFiller);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("actual question directly", evaluation.Correction);
        Assert.True(evaluation.QualityScore < 100);
    }

    [Fact]
    public void ResponseEvaluatorAllowsOneContextualPatiencePhrase()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "No rush—the signal is still strengthening, so take the reading when it stabilizes.");

        Assert.Equal(1, evaluation.HoldingPatternMarkerCount);
        Assert.False(evaluation.HasHoldingPatternFiller);
        Assert.Equal(100, evaluation.QualityScore);
    }

    [Fact]
    public void ResponseEvaluatorRejectsOverlongStackedRomanticFlirting()
    {
        var evaluation = MicaResponseEvaluator.Evaluate(
            "Oh, you charming, attractive menace, watching you solve that mechanism is unfair "
            + "competition for my attention. This entire expedition is practically a date with "
            + "destiny, and I adore you for making every machine jealous of how clever you are. "
            + "The ring rotates because its mechanism transfers angular momentum into the structure, "
            + "which means the offset should predict where the next symbol appears. Nomai machines "
            + "usually reveal their energy flow, while this architecture hides it behind projected "
            + "light, so that contrast may indicate a different engineering culture. We could test "
            + "the theory by moving one lantern, watching the shadow, changing our angle, comparing "
            + "the mural, and then returning to the reservoir. I also need to mention again how "
            + "charming and attractive you are, because apparently one compliment could not possibly "
            + "survive a single expedition turn. Then I can invite you on another date, praise your "
            + "bravado, and keep talking long after the useful answer has already ended.");

        Assert.True(evaluation.IsOverlong);
        Assert.True(evaluation.IntenseFlirtCount > 1);
        Assert.NotNull(evaluation.Correction);
        Assert.Contains("one to three", evaluation.Correction);
        Assert.Contains("Flirting", evaluation.Correction);
    }

    [Fact]
    public void ConversationTrackerRepairsRepeatedOpeningsAndVocalizations()
    {
        var tracker = new MicaConversationQualityTracker();
        var firstText = RichTurn("Hmm", "the ring", false);
        var secondText = RichTurn("Hmm", "the lantern", false);

        _ = tracker.EvaluateAndRemember(
            firstText,
            MicaResponseEvaluator.Evaluate(firstText));
        var second = tracker.EvaluateAndRemember(
            secondText,
            MicaResponseEvaluator.Evaluate(secondText));

        Assert.True(second.RepeatedOpening);
        Assert.True(second.RepeatedVocalization);
        Assert.NotNull(second.Correction);
        Assert.Contains("repetitive", second.Correction);
        Assert.Contains("Retire “hmm”", second.Correction);
        Assert.True(second.AdjustedQualityScore < 100);
    }

    [Fact]
    public void ConversationTrackerEscalatesRepeatedQuietHoldingPattern()
    {
        var tracker = new MicaConversationQualityTracker();
        const string firstText = "No rush; give them space to breathe.";
        const string secondText = "We can keep quiet and wait for them.";

        _ = tracker.EvaluateAndRemember(
            firstText,
            MicaResponseEvaluator.Evaluate(firstText));
        var second = tracker.EvaluateAndRemember(
            secondText,
            MicaResponseEvaluator.Evaluate(secondText));

        Assert.True(second.HoldingPatternDrift);
        Assert.NotNull(second.Correction);
        Assert.Contains("repeated generic waiting", second.Correction);
    }

    [Fact]
    public void ConversationTrackerFlagsAThirdVocalizationReuseInRecentTurns()
    {
        var tracker = new MicaConversationQualityTracker();
        foreach (var (opening, focus) in new[]
                 {
                     ("Heh", "the ring"),
                     ("Oh", "the lantern"),
                     ("Heh", "the mural"),
                     ("Hah", "the tower"),
                 })
        {
            var text = RichTurn(opening, focus, false);
            _ = tracker.EvaluateAndRemember(
                text,
                MicaResponseEvaluator.Evaluate(text));
        }

        var repeated = RichTurn("Heh", "the reservoir", false);
        var result = tracker.EvaluateAndRemember(
            repeated,
            MicaResponseEvaluator.Evaluate(repeated));

        Assert.True(result.RepeatedVocalization);
        Assert.Contains("recent turns", result.Correction);
    }

    [Fact]
    public void ConversationTrackerAllowsAReusedSoundAfterAnInterveningTurn()
    {
        var tracker = new MicaConversationQualityTracker();
        foreach (var (opening, focus) in new[]
                 {
                     ("Oh", "the ring"),
                     ("Wow", "the lantern"),
                 })
        {
            var text = RichTurn(opening, focus, false);
            _ = tracker.EvaluateAndRemember(text, MicaResponseEvaluator.Evaluate(text));
        }

        var repeated = RichTurn("Oh", "the reservoir", false);
        var result = tracker.EvaluateAndRemember(
            repeated,
            MicaResponseEvaluator.Evaluate(repeated));

        Assert.False(result.RepeatedVocalization);
    }

    [Fact]
    public void ConversationTrackerDetectsExpressiveAndPlayfulDroughts()
    {
        var tracker = new MicaConversationQualityTracker();
        const string flatTurn =
            "The lantern mechanism rotates because directed light applies force to the inner ring.";
        MicaConversationContinuityEvaluation? fourth = null;
        MicaConversationContinuityEvaluation? sixth = null;

        for (var index = 1; index <= 6; index++)
        {
            var text = $"{flatTurn} Pass {index} changes the measured angle.";
            var result = tracker.EvaluateAndRemember(
                text,
                MicaResponseEvaluator.Evaluate(text));
            if (index == 4)
            {
                fourth = result;
            }

            if (index == 6)
            {
                sixth = result;
            }
        }

        Assert.NotNull(fourth);
        Assert.True(fourth.ExpressiveDrought);
        Assert.Contains("emotionally flat", fourth.Correction);
        Assert.NotNull(sixth);
        Assert.True(sixth.PlayfulnessDrought);
        Assert.Contains("playful energy", sixth.Correction);
    }

    [Fact]
    public void ConversationTrackerDoesNotDemandPlayfulnessInASolemnTurn()
    {
        var tracker = new MicaConversationQualityTracker();
        const string flatTurn =
            "The lantern mechanism rotates because directed light applies force to the inner ring.";
        for (var index = 1; index <= 5; index++)
        {
            var text = $"{flatTurn} Pass {index} changes the measured angle.";
            _ = tracker.EvaluateAndRemember(text, MicaResponseEvaluator.Evaluate(text));
        }

        const string solemnTurn =
            "This memorial marks a death, and the preserved lantern suggests their grief remained here.";
        var result = tracker.EvaluateAndRemember(
            solemnTurn,
            MicaResponseEvaluator.Evaluate(solemnTurn));

        Assert.False(result.ExpressiveDrought);
        Assert.False(result.PlayfulnessDrought);
    }

    [Fact]
    public void ConversationTrackerRepairsRepeatedQuestionEndings()
    {
        var tracker = new MicaConversationQualityTracker();
        foreach (var (opening, focus) in new[]
                 {
                     ("Hmm", "the ring"),
                     ("Heh", "the lantern"),
                 })
        {
            var text = RichTurn(opening, focus, true);
            _ = tracker.EvaluateAndRemember(
                text,
                MicaResponseEvaluator.Evaluate(text));
        }

        var thirdText = RichTurn("Hah", "the mural", true);
        var third = tracker.EvaluateAndRemember(
            thirdText,
            MicaResponseEvaluator.Evaluate(thirdText));

        Assert.True(third.RepeatedQuestionEnding);
        Assert.NotNull(third.Correction);
        Assert.Contains("Three consecutive turns", third.Correction);
    }

    [Fact]
    public void ConversationTrackerPreventsExpletivesFromBecomingAReflex()
    {
        var tracker = new MicaConversationQualityTracker();
        foreach (var opening in new[] { "Damn", "What the hell" })
        {
            var text = RichTurn(opening, "the mechanism", false);
            _ = tracker.EvaluateAndRemember(
                text,
                MicaResponseEvaluator.Evaluate(text));
        }

        var thirdText = RichTurn("Oh shit", "the reservoir", false);
        var third = tracker.EvaluateAndRemember(
            thirdText,
            MicaResponseEvaluator.Evaluate(thirdText));

        Assert.True(third.ExpletiveOveruse);
        Assert.NotNull(third.Correction);
        Assert.Contains("three of the last four", third.Correction);
    }

    [Fact]
    public void ConversationTrackerAcceptsVariedRichExpeditionTurns()
    {
        var tracker = new MicaConversationQualityTracker();
        var results = new[]
            {
                RichTurn("Hmm", "the ring", false),
                RichTurn("Heh", "the lantern", false),
                RichTurn("Stars above", "the mural", true),
                RichTurn("Wait, wait", "the reservoir", false),
            }
            .Select(text => tracker.EvaluateAndRemember(
                text,
                MicaResponseEvaluator.Evaluate(text)))
            .ToArray();

        Assert.All(results, result => Assert.Null(result.Correction));
        Assert.All(results, result => Assert.Equal(100, result.AdjustedQualityScore));
    }

    [Fact]
    public void ConversationTrackerDoesNotPunishConsecutiveConciseReplies()
    {
        var tracker = new MicaConversationQualityTracker();
        var results = new[]
            {
                "Hmm—the ring is slowing, so I vote we watch its shadow.",
                "Heh, that lantern changed the projection. The mechanism is listening to light.",
                "Oh, the right-hand path is clear now. Let’s take the machine at its word.",
            }
            .Select(text => tracker.EvaluateAndRemember(
                text,
                MicaResponseEvaluator.Evaluate(text)))
            .ToArray();

        Assert.All(results, result => Assert.False(result.ChronicBrevity));
        Assert.All(results, result => Assert.Null(result.Correction));
    }

    [Fact]
    public void ConversationTrackerResetStartsFreshHistory()
    {
        var tracker = new MicaConversationQualityTracker();
        var text = RichTurn("Hmm", "the ring", false);
        _ = tracker.EvaluateAndRemember(text, MicaResponseEvaluator.Evaluate(text));

        tracker.Reset();
        var afterReset = tracker.EvaluateAndRemember(
            text,
            MicaResponseEvaluator.Evaluate(text));

        Assert.False(afterReset.RepeatedOpening);
        Assert.False(afterReset.RepeatedVocalization);
    }

    [Fact]
    public void SessionMetricsProduceAPrivacySafeAcceptanceSummary()
    {
        var tracker = new MicaConversationQualityTracker();
        var metrics = new MicaSessionQualityMetrics();
        var richText = RichTurn("Heh", "the ring", false);
        var richEvaluation = MicaResponseEvaluator.Evaluate(richText);
        var richContinuity = tracker.EvaluateAndRemember(
            richText,
            richEvaluation);
        _ = metrics.Observe(richEvaluation, richContinuity);

        var weakText =
            "Checking that. [laughs] Is this lovely place beautiful enough? Could it perhaps "
            + "be mysterious? Should we merely admire it? Would you like to invent the answer? "
            + "Everything seems wonderful and special, so I will leave every "
            + "actual conclusion to you. The colors are pretty and the view is amazing, while "
            + "all the scenery remains impressive and gorgeous. I have no concrete historical "
            + "connection, physical explanation, opinion, experiment, or preferred direction "
            + "to contribute despite speaking for quite a while.";
        var weakEvaluation = MicaResponseEvaluator.Evaluate(weakText);
        var weakContinuity = tracker.EvaluateAndRemember(
            weakText,
            weakEvaluation);
        var snapshot = metrics.Observe(weakEvaluation, weakContinuity);

        Assert.Equal(2, snapshot.EvaluatedTurns);
        Assert.Equal(2, snapshot.SubstantiveTurns);
        Assert.Equal(1, snapshot.LoreAndCausalityTurns);
        Assert.Equal(1, snapshot.ExpressiveSubstantiveTurns);
        Assert.Equal(1, snapshot.PlayfulSubstantiveTurns);
        Assert.Equal(1, snapshot.ServiceNarrationTurns);
        Assert.Equal(1, snapshot.StageDirectionTurns);
        Assert.Equal(1, snapshot.QuestionDominatedTurns);
        Assert.Equal(0, snapshot.ExpletiveTurns);
        Assert.InRange(snapshot.AverageQualityScore, 0, 99.9);
    }

    [Fact]
    public void SessionMetricsResetRemovesThePreviousExpedition()
    {
        var tracker = new MicaConversationQualityTracker();
        var metrics = new MicaSessionQualityMetrics();
        var text = RichTurn("Damn", "the reservoir", false);
        var evaluation = MicaResponseEvaluator.Evaluate(text);
        var continuity = tracker.EvaluateAndRemember(text, evaluation);
        _ = metrics.Observe(evaluation, continuity);

        metrics.Reset();
        var snapshot = metrics.GetSnapshot();

        Assert.Equal(0, snapshot.EvaluatedTurns);
        Assert.Equal(0, snapshot.SubstantiveTurns);
        Assert.Equal(0, snapshot.ExpletiveTurns);
        Assert.Equal(0, snapshot.AverageQualityScore);
    }

    [Fact]
    public void SessionMetricsRecognizeConciseInformationDensity()
    {
        var tracker = new MicaConversationQualityTracker();
        var metrics = new MicaSessionQualityMetrics();
        const string text =
            "The lantern changes the projection because directed light powers this mechanism, "
            + "so the next door should react to the same experiment.";
        var evaluation = MicaResponseEvaluator.Evaluate(text);
        var continuity = tracker.EvaluateAndRemember(text, evaluation);

        var snapshot = metrics.Observe(evaluation, continuity);

        Assert.Equal(1, snapshot.SubstantiveTurns);
        Assert.Equal(1, snapshot.LoreAndCausalityTurns);
        Assert.Equal(1, snapshot.ConciseInformationDenseTurns);
        Assert.True(snapshot.AverageSubstanceMarkersPerTurn >= 1);
    }

    private static string RichTurn(
        string opening,
        string focus,
        bool endWithQuestion)
    {
        var ending = endWithQuestion
            ? "Wouldn’t our best experiment be to change one variable and watch the shadow?"
            : "I vote we change one variable, watch the shadow, and make the mechanism answer us.";
        return $"{opening}—{focus} is doing something deliciously peculiar. "
            + "The rotating ring and nearby artifact share the same light pattern, which means "
            + "their mechanisms may be coupled rather than decorative. Nomai machines usually "
            + "expose energy flow, but this architecture hides it, so the contrast is useful "
            + "evidence about a different engineering culture. Conservation of momentum predicts "
            + "that adding torque should change the rotation before it changes the projection. "
            + "I adore that you noticed the offset symbol; our gloriously reckless field science "
            + "has acquired manners at last. My theory is that the lantern controls information "
            + $"rather than power. {ending}";
    }
}

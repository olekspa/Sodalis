namespace Sodalis.Configuration;

public sealed class AppPaths
{
    private const string UnresolvedProfile = "unresolved";
    private readonly string _defaultSettingsFile;

    public AppPaths(string? executableDirectory = null, string? dataDirectoryOverride = null)
    {
        ExecutableDirectory = executableDirectory ?? AppContext.BaseDirectory;
        _defaultSettingsFile = FindUpward(
                "sodalis.settings.json",
                Path.Combine("config", "sodalis.settings.json"))
            ?? Path.Combine(ExecutableDirectory, "sodalis.settings.json");
        LoreFile = FindUpward("outer_wilds_complete_lore_and_walkthrough.txt")
            ?? Path.Combine(ExecutableDirectory, "outer_wilds_complete_lore_and_walkthrough.txt");
        ProjectDirectory = FindProjectDirectory()
            ?? Environment.CurrentDirectory;

        DataDirectory = dataDirectoryOverride
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sodalis");
        UserSettingsFile = Path.Combine(DataDirectory, "sodalis.settings.json");
        ProfilesDirectory = Path.Combine(DataDirectory, "profiles");
        ActiveProfileFile = Path.Combine(DataDirectory, "active-profile.json");
        LegacyProgressFile = Path.Combine(DataDirectory, "expedition-progress.json");
        LegacyJournalFile = Path.Combine(DataDirectory, "expedition-journal.jsonl");
        FrameDirectory = Path.Combine(DataDirectory, "frames");
        LogDirectory = Path.Combine(DataDirectory, "logs");
        TelemetryDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OuterWildsTelemetry");
    }

    public string ExecutableDirectory { get; }
    public string SettingsFile =>
        File.Exists(UserSettingsFile) ? UserSettingsFile : _defaultSettingsFile;
    public string DefaultSettingsFile => _defaultSettingsFile;
    public string UserSettingsFile { get; }
    public string LoreFile { get; }
    public string ProjectDirectory { get; }
    public string DataDirectory { get; }
    public string FrameDirectory { get; }
    public string ProfilesDirectory { get; }
    public string ActiveProfileFile { get; }
    public string LegacyProgressFile { get; }
    public string LegacyJournalFile { get; }
    public string ActiveProfileKey => ReadActiveProfileKey() ?? UnresolvedProfile;
    public bool HasActiveProfile => ReadActiveProfileKey() is not null;
    public string ActiveProfileDirectory =>
        Path.Combine(ProfilesDirectory, ActiveProfileKey);
    public string DeliveredFrameDirectory =>
        Path.Combine(ActiveProfileDirectory, "delivered-frames");
    public string SessionSummaryDirectory =>
        Path.Combine(ActiveProfileDirectory, "session-summaries");
    public string ProgressFile =>
        Path.Combine(ActiveProfileDirectory, "expedition-progress.json");
    public string JournalFile =>
        Path.Combine(ActiveProfileDirectory, "expedition-journal.jsonl");
    public string ProgressReadFile =>
        ResolveContinuityReadFile(ProgressFile, LegacyProgressFile);
    public string JournalReadFile =>
        ResolveContinuityReadFile(JournalFile, LegacyJournalFile);
    public string StartupGreetingHistoryFile =>
        Path.Combine(ActiveProfileDirectory, "startup-greeting-history.json");
    public string LogDirectory { get; }
    public string TelemetryDirectory { get; }

    public void EnsureRuntimeDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ProfilesDirectory);
        Directory.CreateDirectory(ActiveProfileDirectory);
        Directory.CreateDirectory(FrameDirectory);
        Directory.CreateDirectory(DeliveredFrameDirectory);
        Directory.CreateDirectory(SessionSummaryDirectory);
        Directory.CreateDirectory(LogDirectory);
    }

    public void SetActiveProfile(string profileKey, string? displayName)
    {
        if (!IsValidProfileKey(profileKey))
        {
            throw new ArgumentException(
                "The Outer Wilds profile key must be a 64-character lowercase SHA-256 value.",
                nameof(profileKey));
        }

        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ProfilesDirectory);
        var temporary = ActiveProfileFile + ".tmp";
        File.WriteAllText(
            temporary,
            System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    profileKey,
                    displayName,
                    updatedAt = DateTimeOffset.UtcNow,
                }));
        File.Move(temporary, ActiveProfileFile, overwrite: true);
        Directory.CreateDirectory(ActiveProfileDirectory);
    }

    public string? ReadActiveProfileKey()
    {
        if (!File.Exists(ActiveProfileFile))
        {
            return null;
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(
                File.ReadAllText(ActiveProfileFile));
            if (!document.RootElement.TryGetProperty(
                    "profileKey",
                    out var profileKeyProperty))
            {
                return null;
            }

            var profileKey = profileKeyProperty.GetString();
            return IsValidProfileKey(profileKey) ? profileKey : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public string ArchiveAndResetActiveProfileData()
    {
        var profileKey = ReadActiveProfileKey()
            ?? throw new InvalidOperationException(
                "No active Outer Wilds profile is available to reset.");
        var source = Path.Combine(ProfilesDirectory, profileKey);
        var backupRoot = Path.Combine(DataDirectory, "profile-reset-backups");
        Directory.CreateDirectory(backupRoot);
        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var destination = Path.Combine(backupRoot, $"{profileKey}.{timestamp}");
        if (Directory.Exists(source))
        {
            Directory.Move(source, destination);
        }
        else
        {
            Directory.CreateDirectory(destination);
        }

        Directory.CreateDirectory(source);
        return destination;
    }

    private static bool IsValidProfileKey(string? value) =>
        value is { Length: 64 }
        && value.All(character =>
            character is >= '0' and <= '9'
            || character is >= 'a' and <= 'f');

    private string ResolveContinuityReadFile(
        string profileFile,
        string legacyFile) =>
        !HasActiveProfile
        && !File.Exists(profileFile)
        && File.Exists(legacyFile)
            ? legacyFile
            : profileFile;

    private string? FindUpward(params string[] relativeCandidates)
    {
        var roots = new[]
        {
            ExecutableDirectory,
            Environment.GetEnvironmentVariable("SODALIS_WORKSPACE"),
            Environment.CurrentDirectory,
        };

        foreach (var root in roots.Where(static value => !string.IsNullOrWhiteSpace(value)))
        {
            var directory = new DirectoryInfo(Path.GetFullPath(root!));
            for (var level = 0; level < 7 && directory is not null; level++, directory = directory.Parent)
            {
                foreach (var relative in relativeCandidates)
                {
                    var candidate = Path.Combine(directory.FullName, relative);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    private string? FindProjectDirectory()
    {
        var agentsFile = FindUpward("AGENTS.md");
        return agentsFile is null ? null : Path.GetDirectoryName(agentsFile);
    }
}

#nullable disable

namespace OuterWildsTelemetry.Trackers;

internal sealed class SemanticObjectMatch
{
    public SemanticObjectMatch(string category, string name, string basis)
    {
        Category = category;
        Name = name;
        Basis = basis;
    }

    public string Category { get; }
    public string Name { get; }
    public string Basis { get; }
}

internal static class SemanticObjectRegistry
{
    private sealed class Entry
    {
        public Entry(string category, string name, params string[] tokens)
        {
            Category = category;
            Name = name;
            Tokens = tokens;
        }

        public string Category { get; }
        public string Name { get; }
        public string[] Tokens { get; }
    }

    // Player-facing identities only: no undiscovered functions or solutions.
    private static readonly Entry[] Entries =
    {
        new("HAZARD", "Ghost Matter", "DarkMatter", "GhostMatter"),
        new("CAMPFIRE", "Campfire", "Campfire", "RoastingStick"),
        new(
            "ARTIFACT",
            "Artifact",
            "DreamLanternItem",
            "DreamLanternController",
            "UnknownArtifact"),
        new(
            "SLIDE_REEL",
            "Slide Reel",
            "SlideReelItem",
            "ItemSlideReel",
            "SlideReelSocket"),
        new("PROJECTION_DEVICE", "Slide Projector", "SlideProjector"),
        new("PROJECTION_DEVICE", "Vision Torch", "VisionTorch"),
        new(
            "PROJECTION_DEVICE",
            "Projection Device",
            "MindProjector",
            "DreamObjectProjector",
            "DreamRaftProjector",
            "DreamTorchRealityProjector"),
        new(
            "PROJECTION_DEVICE",
            "Nomai Projection Device",
            "NomaiProjector",
            "HologramProjector"),
        new("WARP_CORE", "Warp Core", "WarpCore"),
        new("GRAVITY_CRYSTAL", "Gravity Crystal", "GravityCrystal"),
        new(
            "SCOUT_LAUNCHER",
            "Scout Launcher",
            "ProbeLauncher",
            "ScoutLauncher"),
    };

    public static SemanticObjectMatch Match(
        IEnumerable<string> componentTypeNames,
        IEnumerable<string> hierarchyNames,
        string prompt)
    {
        var components = componentTypeNames ?? Array.Empty<string>();
        var hierarchy = hierarchyNames ?? Array.Empty<string>();

        var match = MatchValues(components, "semantic component registry");
        if (match != null)
        {
            return match;
        }

        match = MatchValues(hierarchy, "semantic hierarchy registry");
        return match
            ?? MatchValues(
                new[] { prompt },
                "semantic interaction registry");
    }

    private static SemanticObjectMatch MatchValues(
        IEnumerable<string> values,
        string basis)
    {
        foreach (var entry in Entries)
        {
            if (values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Any(value => entry.Tokens.Any(token =>
                    value.IndexOf(
                        token,
                        StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                return new SemanticObjectMatch(
                    entry.Category,
                    entry.Name,
                    basis);
            }
        }

        return null;
    }
}

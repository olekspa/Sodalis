namespace OuterWildsTelemetry.Trackers;

internal static class ReadableNames
{
    private static readonly Dictionary<AstroObject.Name, string> AstroNames =
        new Dictionary<AstroObject.Name, string>
        {
            [AstroObject.Name.Sun] = "Sun",
            [AstroObject.Name.TimberHearth] = "Timber Hearth",
            [AstroObject.Name.TimberMoon] = "Attlerock",
            [AstroObject.Name.TowerTwin] = "Ash Twin",
            [AstroObject.Name.CaveTwin] = "Ember Twin",
            [AstroObject.Name.BrittleHollow] = "Brittle Hollow",
            [AstroObject.Name.VolcanicMoon] = "Hollow's Lantern",
            [AstroObject.Name.GiantsDeep] = "Giant's Deep",
            [AstroObject.Name.DarkBramble] = "Dark Bramble",
            [AstroObject.Name.Comet] = "Interloper",
            [AstroObject.Name.WhiteHole] = "White Hole",
            [AstroObject.Name.QuantumMoon] = "Quantum Moon",
            [AstroObject.Name.RingWorld] = "Stranger",
            [AstroObject.Name.ProbeCannon] = "Orbital Probe Cannon",
            [AstroObject.Name.SunStation] = "Sun Station",
            [AstroObject.Name.DreamWorld] = "Dream World",
            [AstroObject.Name.Eye] = "Eye of the Universe",
        };

    public static string Astro(AstroObject astroObject)
    {
        if (astroObject == null)
        {
            return null;
        }

        var name = astroObject.GetAstroObjectName();
        if (AstroNames.TryGetValue(name, out var readable))
        {
            return readable;
        }

        var custom = astroObject.GetCustomName();
        return string.IsNullOrWhiteSpace(custom)
            ? Humanize(name.ToString())
            : Humanize(custom);
    }

    public static string Sector(Sector sector)
    {
        if (sector == null)
        {
            return null;
        }

        var id = sector.GetIDString();
        if (!string.IsNullOrWhiteSpace(id))
        {
            return Humanize(TrimTechnicalPrefixes(id));
        }

        return Humanize(sector.GetName().ToString());
    }

    public static string ObjectName(UnityEngine.GameObject gameObject)
    {
        if (gameObject == null)
        {
            return null;
        }

        return Humanize(TrimTechnicalPrefixes(gameObject.name));
    }

    public static string Humanize(string value) =>
        ReadableNameNormalizer.Humanize(value);

    private static string TrimTechnicalPrefixes(string value)
    {
        var result = value;
        foreach (var prefix in new[]
        {
            "Sector_",
            "Sector-",
            "Interact_",
            "Collider_",
            "Prefab_",
            "StreamingGroup_",
        })
        {
            if (result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                result = result.Substring(prefix.Length);
            }
        }

        return result.Replace("(Clone)", "");
    }
}

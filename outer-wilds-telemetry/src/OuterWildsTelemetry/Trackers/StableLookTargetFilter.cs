#nullable disable

namespace OuterWildsTelemetry.Trackers;

internal sealed class LookTargetReading
{
    public string Category { get; set; }
    public string Name { get; set; }
    public float Distance { get; set; }
    public string Prompt { get; set; }
    public string IdentityConfidence { get; set; }
    public string IdentityBasis { get; set; }

    public string Key => $"{Category}|{Name}";
}

internal sealed class StableLookTargetFilter
{
    private string _candidateKey;
    private float _candidateSince;
    private LookTargetReading _stable;

    public LookTargetReading Observe(
        LookTargetReading candidate,
        float now,
        int stableMilliseconds)
    {
        var key = candidate?.Key;
        if (!string.Equals(key, _candidateKey, StringComparison.Ordinal))
        {
            _candidateKey = key;
            _candidateSince = now;
            // Once the gaze changes, the old target is no longer current
            // evidence. Return no target while the replacement stabilizes
            // instead of leaking the previous NPC or object into Voice.
            _stable = null;
            return null;
        }

        if ((now - _candidateSince) * 1000f >= stableMilliseconds)
        {
            _stable = candidate;
        }

        return _stable;
    }

    public void Reset()
    {
        _candidateKey = null;
        _candidateSince = 0;
        _stable = null;
    }
}

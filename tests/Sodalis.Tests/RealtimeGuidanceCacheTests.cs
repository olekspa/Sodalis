using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class RealtimeGuidanceCacheTests
{
    [Fact]
    public void ReturnsPreparedPacketWithoutBlockingWhenRefreshIsRequired()
    {
        var cache = new RealtimeGuidanceCache(TimeSpan.FromSeconds(30));
        var now = DateTimeOffset.Parse("2026-07-29T22:29:40Z");
        cache.Store("profile-a|location-a", "prepared guidance", now);

        var value = cache.Get(
            "profile-a|location-b",
            now.AddSeconds(1),
            out var refreshRequired);

        Assert.Equal("prepared guidance", value);
        Assert.True(refreshRequired);
    }

    [Fact]
    public void FreshMatchingPacketDoesNotRequestRefresh()
    {
        var cache = new RealtimeGuidanceCache(TimeSpan.FromSeconds(30));
        var now = DateTimeOffset.Parse("2026-07-29T22:29:40Z");
        cache.Store("profile-a|location-a", "prepared guidance", now);

        var value = cache.Get(
            "profile-a|location-a",
            now.AddSeconds(5),
            out var refreshRequired);

        Assert.Equal("prepared guidance", value);
        Assert.False(refreshRequired);
    }
}

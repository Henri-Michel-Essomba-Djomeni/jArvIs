using JArvIs.Detection.D09;

namespace JArvIs.Tests.Detection.D09;

public sealed class RateLimiterTests
{
    [Fact]
    public void FifthRequestInSameMinute_IsRejected_ThenAllowedAfterOneMinute()
    {
        var time = new FakeTimeProvider();
        var limiter = new RateLimiter(maxPerMinute: 4, maxPerDay: 500, time);

        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.False(limiter.TryAcquire());

        time.Advance(TimeSpan.FromSeconds(59));
        Assert.False(limiter.TryAcquire());

        time.Advance(TimeSpan.FromSeconds(1)); // exactement 1 minute
        Assert.True(limiter.TryAcquire());
    }

    [Fact]
    public void DailyLimit_IsEnforcedAndResetsAfterOneDay()
    {
        var time = new FakeTimeProvider();
        var limiter = new RateLimiter(maxPerMinute: 10, maxPerDay: 6, time);

        for (int i = 0; i < 6; i++)
            Assert.True(limiter.TryAcquire());

        time.Advance(TimeSpan.FromHours(2));
        Assert.False(limiter.TryAcquire()); // quota journalier toujours atteint

        time.Advance(TimeSpan.FromHours(22)); // 24 h écoulées
        Assert.True(limiter.TryAcquire());
    }
}

namespace JArvIs.Tests.Intelligence.Advice;

internal sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;
    private TimeZoneInfo _localZone;

    public FakeTimeProvider(DateTimeOffset? initialUtc = null, TimeZoneInfo? localTimeZone = null)
    {
        _utcNow = (initialUtc ?? new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)).ToUniversalTime();
        _localZone = localTimeZone ?? TimeZoneInfo.Utc;
    }

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public override TimeZoneInfo LocalTimeZone => _localZone;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

    public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow.ToUniversalTime();

    public void SetLocalTimeZone(TimeZoneInfo zone) => _localZone = zone;
}

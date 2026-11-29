namespace JArvIs.Tests.Detection.D09;

internal sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public FakeTimeProvider(DateTimeOffset? initialUtc = null)
    {
        _utcNow = (initialUtc ?? new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)).ToUniversalTime();
    }

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}

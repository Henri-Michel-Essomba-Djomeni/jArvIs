using JArvIs.Core.Models;
using JArvIs.Decision.Safety;

namespace JArvIs.Tests.Helpers;

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class FakeProcessResolver : IProcessResolver
{
    private readonly ProcessIdentity? _identity;

    public FakeProcessResolver(ProcessIdentity? identity = null) => _identity = identity;

    public ProcessIdentity? Resolve(int processId) => _identity;
}

internal static class TestFindings
{
    public static Finding New(string ruleId, Severity severity, double confidence) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ruleId, severity, confidence, "test");
}
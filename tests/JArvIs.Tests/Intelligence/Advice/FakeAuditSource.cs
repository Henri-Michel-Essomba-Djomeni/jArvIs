using JArvIs.Intelligence.Advice;

namespace JArvIs.Tests.Intelligence.Advice;

internal sealed class FakeAuditSource : IAuditSource
{
    public IReadOnlyList<AdviceCandidate> Candidates { get; set; } = [];

    public int CallCount { get; private set; }

    public Task<IReadOnlyList<AdviceCandidate>> GetCandidatesAsync(CancellationToken ct)
    {
        CallCount++;
        return Task.FromResult(Candidates);
    }
}

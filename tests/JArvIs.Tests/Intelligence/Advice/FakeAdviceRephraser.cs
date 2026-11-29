using JArvIs.Intelligence.Advice;

namespace JArvIs.Tests.Intelligence.Advice;

internal sealed class FakeAdviceRephraser : IAdviceRephraser
{
    private readonly Func<AdviceCandidate, CancellationToken, Task<string?>> _impl;

    public List<AdviceCandidate> ReceivedCandidates { get; } = new();

    public FakeAdviceRephraser(Func<AdviceCandidate, CancellationToken, Task<string?>> impl)
    {
        _impl = impl;
    }

    public Task<string?> RephraseAsync(AdviceCandidate candidate, CancellationToken ct)
    {
        ReceivedCandidates.Add(candidate);
        return _impl(candidate, ct);
    }
}

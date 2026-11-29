using JArvIs.Response.Safety;

namespace JArvIs.Tests.Response;

public class ProcessTargetTests
{
    [Fact]
    public void Format_ThenTryParse_RoundTrips()
    {
        var start = new DateTimeOffset(2026, 11, 28, 10, 30, 0, TimeSpan.Zero);

        var target = ProcessTarget.Format(1234, start);

        Assert.True(ProcessTarget.TryParse(target, out var pid, out var parsed));
        Assert.Equal(1234, pid);
        Assert.Equal(start, parsed);
    }

    [Fact]
    public void TryParse_AcceptsAPidWithoutStartDate()
    {
        Assert.True(ProcessTarget.TryParse("pid:42", out var pid, out var start));
        Assert.Equal(42, pid);
        Assert.Null(start);
    }

    [Theory]
    [InlineData("")]
    [InlineData("42")]
    [InlineData("pid:abc")]
    [InlineData("pid:-5")]
    [InlineData("pid:42;start:pas-une-date")]
    [InlineData("pid:42;autre:1")]
    [InlineData("pid:42;start:2026-11-28T10:00:00Z;en-trop")]
    public void TryParse_RejectsMalformedTargets(string target) =>
        Assert.False(ProcessTarget.TryParse(target, out _, out _));
}
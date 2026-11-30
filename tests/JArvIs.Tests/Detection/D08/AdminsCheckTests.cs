using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Tests.Detection.D08;

public sealed class AdminsCheckTests
{
    [Fact]
    public async Task RunAsync_TwoMembersOrLess_ReturnsPass()
    {
        var result = await new AdminsCheck(new FakeGroupReader(2)).RunAsync(CancellationToken.None);

        Assert.Equal("D08-ADMINS", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_MoreThanTwoMembers_ReturnsWarnLow()
    {
        var result = await new AdminsCheck(new FakeGroupReader(4)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Low, result.Severity);
    }

    [Fact]
    public async Task RunAsync_GroupUnavailable_ReturnsUnknown()
    {
        var result = await new AdminsCheck(new FakeGroupReader(null)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    private sealed class FakeGroupReader(int? count) : ILocalGroupReader
    {
        public int? GetMemberCount(string groupName) => count;
    }
}

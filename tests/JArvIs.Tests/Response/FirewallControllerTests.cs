using System.Net;
using JArvIs.Response.Network;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Response;

public class FirewallControllerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly Guid ActionId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private const string RuleName = "jArvIs-block-11111111-2222-3333-4444-555555555555";

    [Fact]
    public async Task Block_RunsNetshWithAnArgumentList_AndTheRuleIsNamedAfterTheAction()
    {
        var runner = new FakeProcessRunner();

        var result = await new FirewallController(runner).BlockAsync(ActionId, IPAddress.Parse("8.8.8.8"), Ct);

        Assert.True(result.Success);
        var call = Assert.Single(runner.Calls);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "netsh.exe"), call.FileName);
        Assert.Equal(new[]
        {
            "advfirewall", "firewall", "add", "rule", $"name={RuleName}", "dir=out", "action=block", "remoteip=8.8.8.8"
        }, call.Arguments);
    }

    [Fact]
    public async Task Block_WithAnIpv6Address_PassesItAsText()
    {
        var runner = new FakeProcessRunner();

        await new FirewallController(runner).BlockAsync(ActionId, IPAddress.Parse("2606:4700:4700::1111"), Ct);

        Assert.Contains("remoteip=2606:4700:4700::1111", Assert.Single(runner.Calls).Arguments);
    }

    [Theory]
    [InlineData("192.168.1.5")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.1.1")]
    [InlineData("10.1.2.3")]
    [InlineData("::1")]
    public async Task Block_RefusesLocalAddresses_WithoutRunningNetsh(string address)
    {
        var runner = new FakeProcessRunner();

        var result = await new FirewallController(runner).BlockAsync(ActionId, IPAddress.Parse(address), Ct);

        Assert.False(result.Success);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Block_WhenNetshFails_ReportsTheExitCode()
    {
        var runner = new FakeProcessRunner(_ => new ProcessOutput(1, "", "L'opération demandée nécessite une élévation."));

        var result = await new FirewallController(runner).BlockAsync(ActionId, IPAddress.Parse("8.8.8.8"), Ct);

        Assert.False(result.Success);
        Assert.Contains("code 1", result.Message);
    }

    [Fact]
    public async Task Unblock_DeletesTheRuleByName()
    {
        var runner = new FakeProcessRunner();

        var result = await new FirewallController(runner).UnblockAsync(ActionId, Ct);

        Assert.True(result.Success);
        Assert.Equal(new[] { "advfirewall", "firewall", "delete", "rule", $"name={RuleName}" },
            Assert.Single(runner.Calls).Arguments);
    }

    [Fact]
    public async Task Unblock_WhenTheDeleteFailsButTheRuleIsGone_Succeeds()
    {
        var runner = new FakeProcessRunner(_ => new ProcessOutput(1, "Aucune règle ne correspond.", ""));

        var result = await new FirewallController(runner).UnblockAsync(ActionId, Ct);

        Assert.True(result.Success);
        Assert.Contains("déjà absente", result.Message);
        Assert.Equal(2, runner.Calls.Count);
        Assert.Contains("delete", runner.Calls[0].Arguments);
        Assert.Contains("show", runner.Calls[1].Arguments);
    }

    [Fact]
    public async Task Unblock_WhenTheDeleteFailsAndTheRuleStillExists_Fails()
    {
        var runner = new FakeProcessRunner(args =>
            args.Contains("delete") ? new ProcessOutput(1, "", "accès refusé") : new ProcessOutput(0, "Nom de la règle", ""));

        var result = await new FirewallController(runner).UnblockAsync(ActionId, Ct);

        Assert.False(result.Success);
        Assert.Contains("code 1", result.Message);
    }
}
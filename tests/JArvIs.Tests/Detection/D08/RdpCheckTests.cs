using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class RdpCheckTests
{
    private const string TerminalServerKey = @"SYSTEM\CurrentControlSet\Control\Terminal Server";

    [Fact]
    public async Task RunAsync_DenyTsConnections1_ReturnsPass()
    {
        var reg = new FakeRegistryReader(1);
        var result = await new RdpCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-RDP", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_DenyTsConnections0_ReturnsWarnMedium()
    {
        var reg = new FakeRegistryReader(0);
        var result = await new RdpCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
    }

    [Fact]
    public async Task RunAsync_ValueAbsent_ReturnsWarnMedium()
    {
        var reg = new FakeRegistryReader(null);
        var result = await new RdpCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
    }

    private sealed class FakeRegistryReader(object? value) : IRegistryReader
    {
        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName) =>
            hive == RegistryHive.LocalMachine && subKey == TerminalServerKey && valueName == "fDenyTSConnections"
                ? value
                : null;

        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => [];
        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) => null;
        public IReadOnlyList<string>? GetLoadedUserProfileSids() => [];
    }
}

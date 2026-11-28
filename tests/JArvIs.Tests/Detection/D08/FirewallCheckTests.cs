using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class FirewallCheckTests
{
    private const string PolicyBase = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy";

    [Fact]
    public async Task RunAsync_AllProfilesEnabled_ReturnsPass()
    {
        var reg = new FakeRegistryReader();
        reg.SetDword($@"{PolicyBase}\DomainProfile", "EnableFirewall", 1);
        reg.SetDword($@"{PolicyBase}\StandardProfile", "EnableFirewall", 1);
        reg.SetDword($@"{PolicyBase}\PublicProfile", "EnableFirewall", 1);

        var result = await new FirewallCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-FIREWALL", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_OneProfileDisabled_ReturnsFailHigh()
    {
        var reg = new FakeRegistryReader();
        reg.SetDword($@"{PolicyBase}\DomainProfile", "EnableFirewall", 1);
        reg.SetDword($@"{PolicyBase}\StandardProfile", "EnableFirewall", 0);
        reg.SetDword($@"{PolicyBase}\PublicProfile", "EnableFirewall", 1);

        var result = await new FirewallCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
        Assert.Contains("Privé", result.Detail);
    }

    [Fact]
    public async Task RunAsync_MissingProfileValue_ReturnsFailHigh()
    {
        var reg = new FakeRegistryReader();
        reg.SetDword($@"{PolicyBase}\DomainProfile", "EnableFirewall", 1);
        reg.SetDword($@"{PolicyBase}\StandardProfile", "EnableFirewall", 1);

        var result = await new FirewallCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
        Assert.Contains("Public", result.Detail);
    }

    private sealed class FakeRegistryReader : IRegistryReader
    {
        private readonly Dictionary<(RegistryHive, RegistryView, string, string), object?> _values = new();

        public void SetDword(string subKey, string name, int value) =>
            _values[(RegistryHive.LocalMachine, RegistryView.Registry64, subKey, name)] = value;

        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName) =>
            _values.TryGetValue((hive, view, subKey, valueName), out var val) ? val : null;

        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => [];
        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) => null;
        public IReadOnlyList<string>? GetLoadedUserProfileSids() => [];
    }
}

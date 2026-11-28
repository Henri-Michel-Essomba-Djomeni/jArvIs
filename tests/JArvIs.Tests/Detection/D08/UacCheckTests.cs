using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class UacCheckTests
{
    private const string SystemPoliciesKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    [Fact]
    public async Task RunAsync_EnableLua1_ReturnsPass()
    {
        var reg = new FakeRegistryReader(1);
        var result = await new UacCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-UAC", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_EnableLua0_ReturnsFailHigh()
    {
        var reg = new FakeRegistryReader(0);
        var result = await new UacCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
    }

    [Fact]
    public async Task RunAsync_MissingValue_ReturnsFailHigh()
    {
        var reg = new FakeRegistryReader(null);
        var result = await new UacCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
    }

    private sealed class FakeRegistryReader(object? enableLua) : IRegistryReader
    {
        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName) =>
            hive == RegistryHive.LocalMachine && subKey == SystemPoliciesKey && valueName == "EnableLUA"
                ? enableLua
                : null;

        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => [];
        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) => null;
        public IReadOnlyList<string>? GetLoadedUserProfileSids() => [];
    }
}

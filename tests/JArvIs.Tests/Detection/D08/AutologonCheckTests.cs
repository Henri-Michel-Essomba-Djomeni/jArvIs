using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class AutologonCheckTests
{
    private const string WinlogonKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";

    [Fact]
    public async Task RunAsync_NoAutoLogon_ReturnsPass()
    {
        var reg = new FakeRegistryReader("0", null);
        var result = await new AutologonCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-AUTOLOGON", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_ValuesAbsent_ReturnsPass()
    {
        var reg = new FakeRegistryReader(null, null);
        var result = await new AutologonCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_AutoLogonWithPassword_ReturnsFailHigh_WithoutExposingSecret()
    {
        const string secretPassword = "MotDePasseTresSecret#2026!";
        var reg = new FakeRegistryReader("1", secretPassword);

        var result = await new AutologonCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
        Assert.DoesNotContain(secretPassword, result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(secretPassword, result.Recommendation, StringComparison.Ordinal);
    }

    private sealed class FakeRegistryReader(object? autoAdminLogon, object? defaultPassword) : IRegistryReader
    {
        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
        {
            if (hive != RegistryHive.LocalMachine || subKey != WinlogonKey)
                return null;

            return valueName switch
            {
                "AutoAdminLogon" => autoAdminLogon,
                "DefaultPassword" => defaultPassword,
                _ => null
            };
        }

        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => [];
        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) => null;
        public IReadOnlyList<string>? GetLoadedUserProfileSids() => [];
    }
}

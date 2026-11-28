using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class Smb1CheckTests
{
    private const string LanmanKey = @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";

    [Fact]
    public async Task RunAsync_Smb1Zero_ReturnsPass()
    {
        var reg = new FakeRegistryReader(0);
        var result = await new Smb1Check(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-SMB1", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_Smb1One_ReturnsFailHigh()
    {
        var reg = new FakeRegistryReader(1);
        var result = await new Smb1Check(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
    }

    [Fact]
    public async Task RunAsync_Smb1Absent_ReturnsUnknown()
    {
        var reg = new FakeRegistryReader(null);
        var result = await new Smb1Check(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    private sealed class FakeRegistryReader(object? smb1Value) : IRegistryReader
    {
        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName) =>
            hive == RegistryHive.LocalMachine && subKey == LanmanKey && valueName == "SMB1"
                ? smb1Value
                : null;

        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => [];
        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) => null;
        public IReadOnlyList<string>? GetLoadedUserProfileSids() => [];
    }
}

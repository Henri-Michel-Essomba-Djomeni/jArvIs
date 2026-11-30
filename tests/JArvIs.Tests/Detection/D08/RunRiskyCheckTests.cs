using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class RunRiskyCheckTests
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunWowKey = @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Run";

    [Fact]
    public async Task RunAsync_SafeRunEntriesOnly_ReturnsPass()
    {
        var reg = new FakeRegistryReader(["S-1-5-21-1001"]);
        reg.SetValues(RegistryHive.LocalMachine, RunKey, new Dictionary<string, object?>
        {
            ["SecAgent"] = @"""C:\Program Files\Vendor\agent.exe"""
        });

        var result = await new RunRiskyCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-RUN-RISKY", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Theory]
    [InlineData(@"C:\Users\Alice\appdata\local\temp\dropper.exe")]
    [InlineData(@"""C:\Users\Bob\Downloads\setup.exe"" --silent")]
    [InlineData(@"C:\Users\Eve\AppData\Roaming\helper.exe")]
    public async Task RunAsync_RiskyEntryInUserProfileOrWow64_ReturnsWarnMedium(string command)
    {
        var reg = new FakeRegistryReader(["S-1-5-21-1001"]);
        reg.SetValues(RegistryHive.Users, $@"S-1-5-21-1001\{RunKey}", new Dictionary<string, object?>
        {
            ["UpdaterSuspect"] = command
        });

        var result = await new RunRiskyCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
        Assert.Contains("UpdaterSuspect", result.Detail);
    }

    [Fact]
    public async Task RunAsync_RiskyEntryInWow64_ReturnsWarnMedium()
    {
        var reg = new FakeRegistryReader([]);
        reg.SetValues(RegistryHive.LocalMachine, RunWowKey, new Dictionary<string, object?>
        {
            ["LegacyRun"] = @"C:\Users\User\Downloads\tool.exe"
        });

        var result = await new RunRiskyCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
        Assert.Contains("LegacyRun", result.Detail);
    }

    [Fact]
    public async Task RunAsync_AbsentKeys_ReturnsPass()
    {
        var reg = new FakeRegistryReader(null);

        var result = await new RunRiskyCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    private sealed class FakeRegistryReader(IReadOnlyList<string>? sids) : IRegistryReader
    {
        private readonly Dictionary<(RegistryHive, string), IReadOnlyDictionary<string, object?>> _keys = new();

        public void SetValues(RegistryHive hive, string subKey, IReadOnlyDictionary<string, object?> values) =>
            _keys[(hive, subKey)] = values;

        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) =>
            _keys.TryGetValue((hive, subKey), out var vals) ? vals : null;

        public IReadOnlyList<string>? GetLoadedUserProfileSids() => sids;
        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName) => null;
        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => [];
    }
}

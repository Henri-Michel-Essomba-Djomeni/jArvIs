using System.Text.Json;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;

namespace JArvIs.Tests.Detection.D08;

public sealed class OutdatedSoftwareCheckTests : IDisposable
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly string _tempRoot;
    private readonly JArvIsPaths _paths;

    public OutdatedSoftwareCheckTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_d08_sw_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_tempRoot, "rules"));
        _paths = new JArvIsPaths(_tempRoot);
    }

    [Fact]
    public async Task RunAsync_OutdatedSoftwareIn64Or32BitView_ReturnsWarnWithSoftwareName()
    {
        WriteMinVersions([
            new { nom = "NavigateurTest", versionMinimale = "10.5.0" },
            new { nom = "ArchiveurTest", versionMinimale = "20.0" }
        ]);

        var reg = new FakeRegistryReader();
        reg.AddSoftware(RegistryView.Registry64, "NavKey", "NavigateurTest Enterprise", "10.2.1");
        reg.AddSoftware(RegistryView.Registry32, "ArchKey", "ArchiveurTest", "21.0.0");

        var result = await CreateCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal("D08-OUTDATED-SOFTWARE", result.Id);
        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
        Assert.Contains("NavigateurTest Enterprise", result.Detail);
        Assert.DoesNotContain("ArchiveurTest", result.Detail);
    }

    [Fact]
    public async Task RunAsync_ValueARelever_IsIgnored()
    {
        WriteMinVersions([new { nom = "NavigateurTest", versionMinimale = "A_RELEVER" }]);

        var reg = new FakeRegistryReader();
        reg.AddSoftware(RegistryView.Registry64, "NavKey", "NavigateurTest", "1.0.0");

        var result = await CreateCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_MalformedVersion_IsIgnoredWithoutException()
    {
        WriteMinVersions([new { nom = "LecteurTest", versionMinimale = "5.0" }]);

        var reg = new FakeRegistryReader();
        reg.AddSoftware(RegistryView.Registry64, "LectKey", "LecteurTest", "v5-bêta-rc1");

        var result = await CreateCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_SoftwareAbsent_ReturnsPass()
    {
        WriteMinVersions([new { nom = "LogicielIntrouvable", versionMinimale = "99.0" }]);
        var reg = new FakeRegistryReader();

        var result = await CreateCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_MinVersionsFileMissing_ReturnsUnknown()
    {
        var reg = new FakeRegistryReader();
        var result = await CreateCheck(reg).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    private OutdatedSoftwareCheck CreateCheck(IRegistryReader reg) =>
        new(reg, _paths, NullLogger<OutdatedSoftwareCheck>.Instance);

    private void WriteMinVersions(object[] logiciels)
    {
        var payload = new { releveLe = "2026-11-28", source = "test", logiciels };
        File.WriteAllText(
            Path.Combine(_paths.Rules, "min-versions.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, true); } catch { /* nettoyage best-effort */ }
    }

    private sealed class FakeRegistryReader : IRegistryReader
    {
        private readonly Dictionary<(RegistryView View, string SubKeyName), (string Name, string Version)> _entries = new();

        public void AddSoftware(RegistryView view, string subKeyName, string displayName, string displayVersion) =>
            _entries[(view, subKeyName)] = (displayName, displayVersion);

        public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) =>
            hive == RegistryHive.LocalMachine && subKey == UninstallKey
                ? _entries.Keys.Where(k => k.View == view).Select(k => k.SubKeyName).ToArray()
                : [];

        public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
        {
            if (hive != RegistryHive.LocalMachine || !subKey.StartsWith(UninstallKey + @"\", StringComparison.Ordinal))
                return null;

            var keyName = subKey[(UninstallKey.Length + 1)..];
            if (!_entries.TryGetValue((view, keyName), out var entry))
                return null;

            return valueName switch
            {
                "DisplayName" => entry.Name,
                "DisplayVersion" => entry.Version,
                _ => null
            };
        }

        public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey) => null;
        public IReadOnlyList<string>? GetLoadedUserProfileSids() => [];
    }
}

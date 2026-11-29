using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class FileAuditSourceTests
{
    private static string BuildAuditReportJson(params string[] itemsJson) => $$"""
        {
          "generatedAt": "2026-11-29T10:00:00+00:00",
          "items": [
            {{string.Join(",\n", itemsJson)}}
          ]
        }
        """;

    [Fact]
    public async Task GetCandidatesAsync_ReadsAuditEngineFormat_PicksMostRecent_SortsFailThenWarnBySeverityDescending_AndNeverUsesDetail()
    {
        using var root = new TempRoot();
        var paths = new JArvIsPaths(root.Path);
        Directory.CreateDirectory(paths.Logs);

        var olderFile = Path.Combine(paths.Logs, "audit-20261128-090000.json");
        var newerFile = Path.Combine(paths.Logs, "audit-20261129-090000.json");

        File.WriteAllText(olderFile, BuildAuditReportJson(
            """{"id":"OLD-CHECK","title":"Ancien","status":"Fail","severity":"Critical","detail":"SecretOld","recommendation":"Ancienne recommandation"}"""));
        File.SetLastWriteTimeUtc(olderFile, DateTime.UtcNow.AddHours(-2));

        File.WriteAllText(newerFile, BuildAuditReportJson(
            """{"id":"PASS-01","title":"OK","status":"Pass","severity":"Info","detail":"Aucun problème","recommendation":"Aucune action requise."}""",
            """{"id":"WARN-MED","title":"Mises à jour","status":"Warn","severity":"Medium","detail":"Compte Alice C:\\Users\\Alice\\app.exe","recommendation":"Vérifiez les mises à jour Windows."}""",
            """{"id":"FAIL-MED","title":"UAC","status":"Fail","severity":"Medium","detail":"UAC=0","recommendation":"Activez le contrôle de compte utilisateur."}""",
            """{"id":"FAIL-HIGH","title":"Pare-feu","status":"Fail","severity":"High","detail":"Profil Public désactivé","recommendation":"Activez le pare-feu Windows pour tous les profils."}""",
            """{"id":"UNK-01","title":"Inconnu","status":"Unknown","severity":"Info","detail":"WMI absent","recommendation":"Vérifiez manuellement."}"""));
        File.SetLastWriteTimeUtc(newerFile, DateTime.UtcNow);

        var source = new FileAuditSource(paths, NullLogger<FileAuditSource>.Instance);
        var candidates = await source.GetCandidatesAsync(CancellationToken.None);

        Assert.Collection(candidates,
            c =>
            {
                Assert.Equal("FAIL-HIGH", c.Id);
                Assert.Equal("audit", c.Category);
                Assert.Equal("Activez le pare-feu Windows pour tous les profils.", c.FallbackText);
                Assert.DoesNotContain("Profil Public désactivé", c.FallbackText, StringComparison.Ordinal);
            },
            c =>
            {
                Assert.Equal("FAIL-MED", c.Id);
                Assert.Equal("Activez le contrôle de compte utilisateur.", c.FallbackText);
            },
            c =>
            {
                Assert.Equal("WARN-MED", c.Id);
                Assert.Equal("Vérifiez les mises à jour Windows.", c.FallbackText);
                Assert.DoesNotContain("Alice", c.FallbackText, StringComparison.Ordinal);
            });
    }

    [Fact]
    public async Task GetCandidatesAsync_MissingOrInvalidFile_ReturnsEmptyWithoutException()
    {
        using var root = new TempRoot();
        var paths = new JArvIsPaths(root.Path);
        var source = new FileAuditSource(paths, NullLogger<FileAuditSource>.Instance);

        // Dossier absent
        Assert.Empty(await source.GetCandidatesAsync(CancellationToken.None));

        // Dossier présent, aucun fichier
        Directory.CreateDirectory(paths.Logs);
        Assert.Empty(await source.GetCandidatesAsync(CancellationToken.None));

        // Fichier vide
        var emptyFile = Path.Combine(paths.Logs, "audit-20261129-010000.json");
        File.WriteAllText(emptyFile, "   ");
        File.SetLastWriteTimeUtc(emptyFile, DateTime.UtcNow.AddMinutes(-5));
        Assert.Empty(await source.GetCandidatesAsync(CancellationToken.None));

        // Fichier invalide le plus récent
        var invalidFile = Path.Combine(paths.Logs, "audit-20261129-020000.json");
        File.WriteAllText(invalidFile, "{ pas du json valide");
        File.SetLastWriteTimeUtc(invalidFile, DateTime.UtcNow);
        Assert.Empty(await source.GetCandidatesAsync(CancellationToken.None));
    }
}

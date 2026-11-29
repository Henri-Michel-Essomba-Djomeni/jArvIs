using System.Text.Json;
using JArvIs.Core.Ipc;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

/// <summary>Test d'intégration en mémoire pour le scénario S11 (chapitre 29).</summary>
public sealed class AdviceScenarioS11Tests : IDisposable
{
    private readonly TempRoot _root = new();

    [Fact]
    public async Task ScenarioS11_FailingAuditAppears_IgnoredDisappears7Days_DisabledCategoryProducesNoAuditAdvice()
    {
        var paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(paths.Config);
        Directory.CreateDirectory(paths.Rules);
        Directory.CreateDirectory(paths.Logs);

        var configPath = Path.Combine(paths.Config, "advice.json");
        File.WriteAllText(configPath, """
            {
              "enabled": true,
              "frequencyHours": 24,
              "categories": { "audit": true, "habits": false },
              "quietHours": [ "22:00", "07:00" ]
            }
            """);

        File.WriteAllText(Path.Combine(paths.Rules, "advice.fr.json"), """
            [
              { "id": "HAB-UPDATES-01", "category": "habits", "text": "Pensez aux mises à jour Windows." }
            ]
            """);

        var auditPath = Path.Combine(paths.Logs, "audit-20261129-100000.json");
        File.WriteAllText(auditPath, """
            {
              "generatedAt": "2026-11-29T10:00:00+00:00",
              "items": [
                {
                  "id": "D08-FIREWALL",
                  "title": "Pare-feu Windows",
                  "status": "Fail",
                  "severity": "High",
                  "detail": "Profil Public inactif sur poste C:\\Users\\Bob\\Machine",
                  "recommendation": "Activez le pare-feu Windows pour tous les profils réseau."
                }
              ]
            }
            """);

        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero));
        var log = new InMemoryAdviceLog();
        using var service = new AdviceService(
            new AdviceConfigProvider(paths, NullLogger<AdviceConfigProvider>.Instance),
            new FileAuditSource(paths, NullLogger<FileAuditSource>.Instance),
            new HabitCatalog(paths, NullLogger<HabitCatalog>.Instance),
            log,
            new PassthroughRephraser(),
            NullLogger<AdviceService>.Instance,
            time);
        var ipc = new AdviceIpcHandler(service, NullLogger<AdviceIpcHandler>.Instance);

        // 1. Un contrôle D08 en échec apparaît (sans le champ Detail)
        var shownObj = await ipc.HandleAsync(
            AdviceMessages.GetAdvice,
            JsonDocument.Parse("""{"onUiLaunch":true}""").RootElement,
            CancellationToken.None);
        var shown = Assert.IsType<global::JArvIs.Intelligence.Advice.Advice>(shownObj);
        Assert.Equal("D08-FIREWALL", shown.Id);
        Assert.Equal("Activez le pare-feu Windows pour tous les profils réseau.", shown.Text);
        Assert.DoesNotContain("Bob", shown.Text, StringComparison.Ordinal);

        // 2. L'utilisateur l'ignore : il disparaît pendant 7 jours
        var markRes = await ipc.HandleAsync(
            AdviceMessages.MarkAdvice,
            JsonDocument.Parse("""{"id":"D08-FIREWALL","status":"ignored"}""").RootElement,
            CancellationToken.None);
        Assert.True(JsonSerializer.SerializeToElement(markRes, IpcJson.Options).GetProperty("ok").GetBoolean());

        time.Advance(TimeSpan.FromDays(6));
        Assert.Null(await ipc.HandleAsync(
            AdviceMessages.GetAdvice,
            JsonDocument.Parse("""{"onUiLaunch":true}""").RootElement,
            CancellationToken.None));

        // 3. À J+7 il redevient éligible, sauf si la catégorie audit est désactivée
        time.Advance(TimeSpan.FromDays(1));
        File.WriteAllText(configPath, """
            {
              "enabled": true,
              "frequencyHours": 24,
              "categories": { "audit": false, "habits": false },
              "quietHours": [ "22:00", "07:00" ]
            }
            """);
        File.SetLastWriteTimeUtc(configPath, DateTime.UtcNow.AddMinutes(1));

        var afterDisable = await ipc.HandleAsync(
            AdviceMessages.GetAdvice,
            JsonDocument.Parse("""{"onUiLaunch":true}""").RootElement,
            CancellationToken.None);
        Assert.Null(afterDisable);
    }

    public void Dispose() => _root.Dispose();
}

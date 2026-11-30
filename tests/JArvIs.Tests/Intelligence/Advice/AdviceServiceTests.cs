using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class AdviceServiceTests : IDisposable
{
    private readonly TempRoot _root = new();
    private readonly JArvIsPaths _paths;
    private readonly string _configPath;
    private readonly string _rulesPath;

    public AdviceServiceTests()
    {
        _paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(_paths.Config);
        Directory.CreateDirectory(_paths.Rules);
        Directory.CreateDirectory(_paths.Logs);
        _configPath = Path.Combine(_paths.Config, "advice.json");
        _rulesPath = Path.Combine(_paths.Rules, "advice.fr.json");

        WriteHabits(
            ("HAB-01", "Premier conseil d'habitude."),
            ("HAB-02", "Deuxième conseil d'habitude."));
        WriteConfig(enabled: true, frequencyHours: 24, audit: true, habits: true);
    }

    private void WriteConfig(
        bool enabled = true,
        int frequencyHours = 24,
        bool audit = true,
        bool habits = true,
        string quietStart = "22:00",
        string quietEnd = "07:00")
    {
        File.WriteAllText(_configPath, $$"""
            {
              "enabled": {{enabled.ToString().ToLowerInvariant()}},
              "frequencyHours": {{frequencyHours}},
              "categories": {
                "audit": {{audit.ToString().ToLowerInvariant()}},
                "habits": {{habits.ToString().ToLowerInvariant()}}
              },
              "quietHours": [ "{{quietStart}}", "{{quietEnd}}" ]
            }
            """);
        File.SetLastWriteTimeUtc(_configPath, DateTime.UtcNow.AddMinutes(1));
    }

    private void WriteHabits(params (string Id, string Text)[] habits)
    {
        var items = habits.Select(h => $$"""{ "id": "{{h.Id}}", "category": "habits", "text": "{{h.Text}}" }""");
        File.WriteAllText(_rulesPath, "[\n" + string.Join(",\n", items) + "\n]");
        File.SetLastWriteTimeUtc(_rulesPath, DateTime.UtcNow.AddMinutes(1));
    }

    private AdviceService CreateService(
        FakeTimeProvider? time = null,
        IAuditSource? auditSource = null,
        IAdviceRephraser? rephraser = null,
        InMemoryAdviceLog? log = null,
        TimeSpan? rephraseTimeout = null)
    {
        var configProvider = new AdviceConfigProvider(_paths, NullLogger<AdviceConfigProvider>.Instance);
        var catalog = new HabitCatalog(_paths, NullLogger<HabitCatalog>.Instance);
        return new AdviceService(
            configProvider,
            auditSource ?? new FakeAuditSource(),
            catalog,
            log ?? new InMemoryAdviceLog(),
            rephraser ?? new PassthroughRephraser(),
            NullLogger<AdviceService>.Instance,
            time ?? new FakeTimeProvider(),
            rephraseTimeout);
    }

    [Fact]
    public async Task FailingAuditCheck_IsProposedBeforeHabitAdvice()
    {
        var audit = new FakeAuditSource
        {
            Candidates =
            [
                new AdviceCandidate("D08-FIREWALL", "audit", "Activez le pare-feu Windows.", 103),
                new AdviceCandidate("D08-UPDATES", "audit", "Vérifiez les mises à jour.", 2)
            ]
        };
        using var service = CreateService(auditSource: audit);

        var advice = await service.GetAdviceAsync(onUiLaunch: false, CancellationToken.None);

        Assert.NotNull(advice);
        Assert.Equal("D08-FIREWALL", advice!.Id);
        Assert.Equal("audit", advice.Category);
        Assert.Equal("audit", advice.Source);
        Assert.Equal("Activez le pare-feu Windows.", advice.Text);
    }

    [Fact]
    public async Task WithoutAuditFailure_SelectsHabitsInFileOrder_AndBothDisabledReturnsNull()
    {
        using var service = CreateService();

        var first = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal("HAB-01", first!.Id);
        Assert.Equal("habits", first.Category);
        Assert.True(await service.MarkAsync("HAB-01", AdviceStatus.Read, CancellationToken.None));

        var second = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.NotNull(second);
        Assert.Equal("HAB-02", second!.Id);
        Assert.True(await service.MarkAsync("HAB-02", AdviceStatus.Read, CancellationToken.None));

        // Les deux catégories désactivées : aucun conseil
        WriteConfig(enabled: true, audit: false, habits: false);
        var time = new FakeTimeProvider();
        using var disabledService = CreateService(time: time);
        Assert.Null(await disabledService.GetAdviceAsync(onUiLaunch: true, CancellationToken.None));
    }

    [Fact]
    public async Task AuditCategoryDisabled_NeverProposesAuditAdviceEvenWhenCheckFails()
    {
        WriteConfig(audit: false, habits: true);
        var audit = new FakeAuditSource
        {
            Candidates = [new AdviceCandidate("D08-FIREWALL", "audit", "Activez le pare-feu.", 103)]
        };
        using var service = CreateService(auditSource: audit);

        var advice = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);

        Assert.NotNull(advice);
        Assert.Equal("HAB-01", advice!.Id);
        Assert.Equal("habits", advice.Category);
    }

    [Theory]
    [InlineData(AdviceStatus.Ignored)]
    [InlineData(AdviceStatus.Read)]
    public async Task IgnoredOrReadAdvice_IsAbsentAtDay6_AndEligibleAgainAtDay7(AdviceStatus status)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
        var audit = new FakeAuditSource
        {
            Candidates = [new AdviceCandidate("D08-FIREWALL", "audit", "Activez le pare-feu.", 103)]
        };
        WriteConfig(audit: true, habits: false); // isoler le comportement du conseil ciblé
        using var service = CreateService(time: time, auditSource: audit);

        var first = await service.GetAdviceAsync(onUiLaunch: false, CancellationToken.None);
        Assert.Equal("D08-FIREWALL", first!.Id);

        Assert.True(await service.MarkAsync("D08-FIREWALL", status, CancellationToken.None));

        time.Advance(TimeSpan.FromDays(6));
        Assert.Null(await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None));

        time.Advance(TimeSpan.FromDays(1)); // J+7 exact
        var again = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.NotNull(again);
        Assert.Equal("D08-FIREWALL", again!.Id);
    }

    [Fact]
    public async Task AuditCheckReturningToPass_IsNoLongerProposed()
    {
        var audit = new FakeAuditSource
        {
            Candidates = [new AdviceCandidate("D08-FIREWALL", "audit", "Activez le pare-feu.", 103)]
        };
        WriteConfig(audit: true, habits: false);
        using var service = CreateService(auditSource: audit);

        var first = await service.GetAdviceAsync(onUiLaunch: false, CancellationToken.None);
        Assert.Equal("D08-FIREWALL", first!.Id);

        // Le contrôle repasse en Pass dans le dernier rapport : il disparaît de IAuditSource
        audit.Candidates = [];
        var next = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.Null(next);
    }

    [Fact]
    public async Task QuietHours_BlocksAt2300And0300_AllowsAt0700And1200_UsingLocalTime()
    {
        // Fuseau local UTC+2 pour vérifier explicitement l'utilisation de l'heure locale
        var utcPlus2 = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "UTC+2", "UTC+2");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 21, 0, 0, TimeSpan.Zero), utcPlus2); // 23:00 local
        using var service = CreateService(time: time);

        // 23:00 local -> calme
        Assert.Null(await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None));

        // 03:00 local (+4h) -> calme
        time.Advance(TimeSpan.FromHours(4));
        Assert.Null(await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None));

        // 07:00 local (+4h, borne de fin exclusive) -> conseil autorisé
        time.Advance(TimeSpan.FromHours(4));
        var morning = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.NotNull(morning);

        Assert.True(await service.MarkAsync(morning!.Id, AdviceStatus.Read, CancellationToken.None));

        // 12:00 local (+5h) -> conseil autorisé
        time.Advance(TimeSpan.FromHours(5));
        var noon = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.NotNull(noon);
    }

    [Fact]
    public async Task FrequencyHours_BlocksAutomaticSelectionBeforeDelay_ButAllowsOnUiLaunch()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero));
        using var service = CreateService(time: time);

        var first = await service.GetAdviceAsync(onUiLaunch: false, CancellationToken.None);
        Assert.Equal("HAB-01", first!.Id);
        Assert.True(await service.MarkAsync("HAB-01", AdviceStatus.Read, CancellationToken.None));

        // Avant frequencyHours (24 h) : aucune sélection automatique
        time.Advance(TimeSpan.FromHours(10));
        Assert.Null(await service.GetAdviceAsync(onUiLaunch: false, CancellationToken.None));

        // Avec onUiLaunch = true : un conseil est sélectionné immédiatement
        var onLaunch = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
        Assert.NotNull(onLaunch);
        Assert.Equal("HAB-02", onLaunch!.Id);
    }

    [Fact]
    public async Task EnabledFalse_ReturnsNull()
    {
        WriteConfig(enabled: false);
        var audit = new FakeAuditSource
        {
            Candidates = [new AdviceCandidate("D08-FIREWALL", "audit", "Activez le pare-feu.", 103)]
        };
        using var service = CreateService(auditSource: audit);

        Assert.Null(await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None));
    }

    [Fact]
    public async Task Rephrasing_UsesRephrasedTextWhenValid_AndFallsBackOnNullEmptyExceptionTimeoutOrTooLong()
    {
        var fallback = "Activez le pare-feu Windows.";

        // 1. Texte reformulé valide utilisé
        var okRephraser = new FakeAdviceRephraser((_, _) => Task.FromResult<string?>("  Pensez à activer votre pare-feu !  "));
        using (var svc = CreateService(rephraser: okRephraser))
        {
            var a = await svc.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
            Assert.Equal("Pensez à activer votre pare-feu !", a!.Text);
        }

        // 2. Null, vide, trop long (> 400 car.), exception, délai dépassé -> texte de repli
        Func<AdviceCandidate, CancellationToken, Task<string?>>[] fallbackCases =
        [
            (_, _) => Task.FromResult<string?>(null),
            (_, _) => Task.FromResult<string?>("   "),
            (_, _) => Task.FromResult<string?>(new string('a', AdviceService.MaxRephrasedLength + 1)),
            (_, _) => throw new InvalidOperationException("Panne LLM simulée"),
            async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return "Trop tard";
            }
        ];

        foreach (var impl in fallbackCases)
        {
            var rephraser = new FakeAdviceRephraser(impl);
            var audit = new FakeAuditSource
            {
                Candidates = [new AdviceCandidate("D08-FIREWALL", "audit", fallback, 103)]
            };
            using var svc = CreateService(
                auditSource: audit,
                rephraser: rephraser,
                log: new InMemoryAdviceLog(),
                rephraseTimeout: TimeSpan.FromMilliseconds(30));

            var advice = await svc.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);
            Assert.NotNull(advice);
            Assert.Equal(fallback, advice!.Text);
        }
    }

    [Fact]
    public async Task FileAuditSourceToRephraser_NeverPassesDetailOrUserPath()
    {
        var reportPath = Path.Combine(_paths.Logs, "audit-20261129-100000.json");
        File.WriteAllText(reportPath, """
            {
              "generatedAt": "2026-11-29T10:00:00+00:00",
              "items": [
                {
                  "id": "D08-RUN-RISKY",
                  "title": "Programmes au démarrage",
                  "status": "Fail",
                  "severity": "High",
                  "detail": "Entrée suspecte C:\\Users\\Dupont\\AppData\\Local\\evil.exe",
                  "recommendation": "Vérifiez les programmes lancés au démarrage dans les paramètres."
                }
              ]
            }
            """);

        var rephraser = new FakeAdviceRephraser((_, _) => Task.FromResult<string?>(null));
        var fileAuditSource = new FileAuditSource(_paths, NullLogger<FileAuditSource>.Instance);
        using var service = CreateService(auditSource: fileAuditSource, rephraser: rephraser);

        var advice = await service.GetAdviceAsync(onUiLaunch: true, CancellationToken.None);

        Assert.NotNull(advice);
        var sentToLlm = Assert.Single(rephraser.ReceivedCandidates);
        Assert.DoesNotContain("Dupont", sentToLlm.FallbackText, StringComparison.Ordinal);
        Assert.DoesNotContain(@"C:\", sentToLlm.FallbackText, StringComparison.Ordinal);
        Assert.DoesNotContain("Dupont", advice!.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(@"C:\", advice.Text, StringComparison.Ordinal);
    }

    public void Dispose() => _root.Dispose();
}

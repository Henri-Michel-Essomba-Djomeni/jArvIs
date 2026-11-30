using System.Text.Json;
using JArvIs.Core.Ipc;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class AdviceIpcHandlerTests : IDisposable
{
    private readonly TempRoot _root = new();
    private readonly JArvIsPaths _paths;

    public AdviceIpcHandlerTests()
    {
        _paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(_paths.Config);
        Directory.CreateDirectory(_paths.Rules);
        File.WriteAllText(Path.Combine(_paths.Rules, "advice.fr.json"), """
            [
              { "id": "HAB-01", "category": "habits", "text": "Verrouillez votre session." }
            ]
            """);
    }

    private AdviceIpcHandler CreateHandler(out AdviceService service, FakeTimeProvider? time = null)
    {
        var clock = time ?? new FakeTimeProvider();
        service = new AdviceService(
            new AdviceConfigProvider(_paths, NullLogger<AdviceConfigProvider>.Instance),
            new FakeAuditSource(),
            new HabitCatalog(_paths, NullLogger<HabitCatalog>.Instance),
            new InMemoryAdviceLog(),
            new PassthroughRephraser(),
            NullLogger<AdviceService>.Instance,
            clock);
        return new AdviceIpcHandler(service, NullLogger<AdviceIpcHandler>.Instance);
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public async Task GetAdvice_ReturnsPendingAdviceOrNull_AndRequiresAdminIsFalse()
    {
        var time = new FakeTimeProvider();
        var handler = CreateHandler(out var service, time);
        using var _ = service;

        Assert.Contains(AdviceMessages.GetAdvice, handler.MessageTypes);
        Assert.Contains(AdviceMessages.MarkAdvice, handler.MessageTypes);
        Assert.False(handler.RequiresAdmin(AdviceMessages.GetAdvice));
        Assert.False(handler.RequiresAdmin(AdviceMessages.MarkAdvice));

        var first = await handler.HandleAsync(AdviceMessages.GetAdvice, Parse("{}"), CancellationToken.None);
        var advice = Assert.IsType<global::JArvIs.Intelligence.Advice.Advice>(first);
        Assert.Equal("HAB-01", advice.Id);

        // Marquer lu -> sans onUiLaunch et avant 24 h, GetAdvice retourne null
        var markResult = await handler.HandleAsync(
            AdviceMessages.MarkAdvice,
            Parse("""{"id":"HAB-01","status":"read"}"""),
            CancellationToken.None);
        var markJson = JsonSerializer.SerializeToElement(markResult, IpcJson.Options);
        Assert.True(markJson.GetProperty("ok").GetBoolean());

        var afterMark = await handler.HandleAsync(
            AdviceMessages.GetAdvice,
            Parse("""{"onUiLaunch":false}"""),
            CancellationToken.None);
        Assert.Null(afterMark);
    }

    [Fact]
    public async Task MarkAdvice_ValidatesIdAndStatus_AndRejectsInvalidPayloadsCleanly()
    {
        var handler = CreateHandler(out var service);
        using var _ = service;

        // Id inexistant -> erreur propre
        var unknownIdRes = await handler.HandleAsync(
            AdviceMessages.MarkAdvice,
            Parse("""{"id":"UNKNOWN-ID","status":"ignored"}"""),
            CancellationToken.None);
        var unknownJson = JsonSerializer.SerializeToElement(unknownIdRes, IpcJson.Options);
        Assert.False(unknownJson.GetProperty("ok").GetBoolean());
        Assert.Equal("unknown_advice_id", unknownJson.GetProperty("error").GetString());

        // Statuts invalides (ex. "shown" ou autre) ou payload malformé -> erreur propre, aucune exception
        string[] badPayloads =
        [
            "\"chaine\"",
            "{}",
            """{"id":"HAB-01","status":"shown"}""",
            """{"id":"","status":"read"}""",
            """{"id":"HAB-01","status":123}"""
        ];

        foreach (var raw in badPayloads)
        {
            var res = await handler.HandleAsync(AdviceMessages.MarkAdvice, Parse(raw), CancellationToken.None);
            var json = JsonSerializer.SerializeToElement(res, IpcJson.Options);
            Assert.False(json.GetProperty("ok").GetBoolean());
            Assert.Equal("invalid_payload", json.GetProperty("error").GetString());
        }

        // GetAdvice avec payload invalide -> erreur propre, aucune exception
        var badGet = await handler.HandleAsync(AdviceMessages.GetAdvice, Parse("""{"onUiLaunch":"oui"}"""), CancellationToken.None);
        var badGetJson = JsonSerializer.SerializeToElement(badGet, IpcJson.Options);
        Assert.False(badGetJson.GetProperty("ok").GetBoolean());
        Assert.Equal("invalid_payload", badGetJson.GetProperty("error").GetString());
    }

    public void Dispose() => _root.Dispose();
}

using System.Text.Json;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Intelligence.Explanation;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

public class AssistantIpcHandlerTests
{
    private sealed class FakeIncidentRepository : IIncidentRepository
    {
        public IncidentReport? Report { get; set; }
        public Guid? RequestedId { get; private set; }

        public Task UpsertAsync(Incident incident, int riskScore, string status, string? decisionJson, CancellationToken ct) =>
            Task.CompletedTask;

        public Task AddFindingAsync(Finding finding, Guid? incidentId, CancellationToken ct) => Task.CompletedTask;

        public Task AddEventAsync(SecurityEvent securityEvent, CancellationToken ct) => Task.CompletedTask;

        public Task<IncidentRecord?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult<IncidentRecord?>(null);

        public Task<IReadOnlyList<IncidentRecord>> ListAsync(string? status, int limit, CancellationToken ct)
        {
            IReadOnlyList<IncidentRecord> list = Report is null
                ? Array.Empty<IncidentRecord>()
                : new[] { new IncidentRecord(Report.Incident, Report.Decision.RiskScore, "open", null, DateTimeOffset.UtcNow, null) };
            return Task.FromResult(list);
        }

        public Task<IncidentReport?> GetReportAsync(Guid id, CancellationToken ct)
        {
            RequestedId = id;
            return Task.FromResult(Report is not null && Report.Incident.Id == id ? Report : null);
        }
    }

    private static (AssistantIpcHandler Handler, FakeIncidentRepository Repository) Create()
    {
        var client = new LlmClient(Array.Empty<ILlmProvider>(), NullLogger<LlmClient>.Instance);
        var explainer = new Explainer(client, new PromptBuilder(new Redactor()),
            new TemplateExplainer(ExplanationTestData.RepoCatalog()));
        var repository = new FakeIncidentRepository();
        return (new AssistantIpcHandler(explainer, repository, NullLogger<AssistantIpcHandler>.Instance), repository);
    }

    private static JsonElement Payload(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static JsonElement ToJson(object? result) =>
        JsonDocument.Parse(JsonSerializer.Serialize(result, IpcJson.Options)).RootElement.Clone();

    [Fact]
    public void Handler_IsForAskAssistant_AndNotAdminOnly()
    {
        var (handler, _) = Create();

        Assert.Contains("AskAssistant", handler.MessageTypes);
        Assert.False(handler.RequiresAdmin("AskAssistant"));
    }

    [Fact]
    public async Task HandleAsync_WithIncidentId_ExplainsThatIncident()
    {
        var (handler, repository) = Create();
        repository.Report = ExplanationTestData.NewReport(80);
        var id = repository.Report.Incident.Id;

        var result = ToJson(await handler.HandleAsync("AskAssistant",
            Payload($$"""{ "question": "pourquoi avez-vous réagi ?", "incidentId": "{{id}}" }"""), CancellationToken.None));

        Assert.Equal(id, repository.RequestedId);
        Assert.StartsWith("Menace probable", result.GetProperty("answer").GetString());
        Assert.False(result.GetProperty("onlineAvailable").GetBoolean());
        Assert.Equal(LlmSources.Offline, result.GetProperty("source").GetString());
    }

    [Fact]
    public async Task HandleAsync_WithoutIncidentId_UsesTheMostRecentIncident()
    {
        var (handler, repository) = Create();
        repository.Report = ExplanationTestData.NewReport(45);

        var result = ToJson(await handler.HandleAsync("AskAssistant",
            Payload("""{ "question": "pourquoi ?" }"""), CancellationToken.None));

        Assert.Equal(repository.Report.Incident.Id, repository.RequestedId);
        Assert.StartsWith("Activité suspecte", result.GetProperty("answer").GetString());
    }

    [Fact]
    public async Task HandleAsync_UnknownIncident_SaysThereIsNothingToExplain()
    {
        var (handler, _) = Create();

        var result = ToJson(await handler.HandleAsync("AskAssistant",
            Payload($$"""{ "question": "pourquoi ?", "incidentId": "{{Guid.NewGuid()}}" }"""), CancellationToken.None));

        Assert.Equal(Explainer.NoIncidentAnswer, result.GetProperty("answer").GetString());
    }

    [Theory]
    [InlineData("""{ }""")]
    [InlineData("""{ "question": "" }""")]
    [InlineData("""{ "question": 12 }""")]
    [InlineData("""{ "question": "pourquoi ?", "incidentId": "pas-un-guid" }""")]
    [InlineData("""[ "pourquoi ?" ]""")]
    public async Task HandleAsync_InvalidPayload_AnswersPolitely_WithoutThrowing(string json)
    {
        var (handler, _) = Create();

        var result = ToJson(await handler.HandleAsync("AskAssistant", Payload(json), CancellationToken.None));

        Assert.Equal("Je n'ai pas compris la question.", result.GetProperty("answer").GetString());
    }
}

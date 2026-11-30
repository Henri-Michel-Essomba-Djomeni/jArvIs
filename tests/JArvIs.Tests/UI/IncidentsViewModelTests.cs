using System.Text.Json;
using JArvIs.UI.Services;
using JArvIs.UI.ViewModels;
using Xunit;
using FakeServer = JArvIs.Tests.UI.IpcClientTests.FakeServer;

namespace JArvIs.Tests.UI;

public class IncidentsViewModelTests
{
    private const string Id1 = "11111111-1111-1111-1111-111111111111";

    private const string OneIncident = """
        [{"id":"11111111-1111-1111-1111-111111111111","openedAt":"2026-11-30T10:00:00+00:00","updatedAt":"2026-11-30T10:05:00+00:00","status":"Open","riskScore":55,"subjectPath":"C:/jarvis-lab/a.exe","subjectPid":4242}]
        """;

    private const string ReportWithPid = """
        {"incident":{"id":"11111111-1111-1111-1111-111111111111","openedAt":"2026-11-30T10:00:00+00:00","subjectPath":"C:/jarvis-lab/a.exe","subjectProcessId":4242},"findings":[{"ruleId":"D07-AUTORUN","severity":"Medium","confidence":0.9,"summary":"autorun.inf présent"}],"decision":{"riskScore":55,"requiresUserConfirmation":true,"reasoning":"Support USB suspect"},"actions":[]}
        """;

    private const string ReportWithoutPid = """
        {"incident":{"id":"11111111-1111-1111-1111-111111111111","openedAt":"2026-11-30T10:00:00+00:00","subjectPath":"C:/jarvis-lab/a.exe","subjectProcessId":null},"findings":[],"decision":{"riskScore":55,"requiresUserConfirmation":true,"reasoning":"x"},"actions":[]}
        """;

    private const string ReportWithEvents = """
        {"incident":{"id":"11111111-1111-1111-1111-111111111111","openedAt":"2026-11-30T10:00:00+00:00","subjectPath":"C:/jarvis-lab/a.exe","subjectProcessId":4242},"events":[{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","timestamp":"2026-11-30T10:00:09+00:00","source":"D03.Network","kind":"ConnectionOpened","processId":4242,"path":null,"sha256":null,"data":{}},{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","timestamp":"2026-11-30T10:00:01+00:00","source":"D02.Process","kind":"ProcessStarted","processId":4242,"path":"C:/jarvis-lab/a.exe","sha256":null,"data":{}}],"findings":[],"decision":{"riskScore":55,"requiresUserConfirmation":true,"reasoning":"x"},"actions":[]}
        """;

    // Le tube nommé transporte une ligne JSON par message : on retire donc les retours à la ligne.
    private static string Reply(JsonElement request, string payloadJson) =>
        "{\"id\":\"" + request.GetProperty("id").GetString() + "\",\"payload\":"
        + payloadJson.ReplaceLineEndings("").Trim() + "}";

    private static string ReplyError(JsonElement request, string code) =>
        "{\"id\":\"" + request.GetProperty("id").GetString() + "\",\"error\":\"" + code + "\"}";

    private static IncidentsViewModel NewViewModel(IpcClient client) =>
        new(client, action => action(), TimeSpan.FromMilliseconds(50));

    /// <summary>Charge un incident, le sélectionne et attend que son détail soit affiché.</summary>
    private static async Task<IncidentsViewModel> OpenIncidentAsync(
        FakeServer server, IpcClient client, string reportJson = ReportWithPid)
    {
        var vm = NewViewModel(client);

        var load = vm.LoadAsync();
        var listRequest = await server.ReadRequestAsync();
        await server.SendAsync(Reply(listRequest, OneIncident));
        await load;

        vm.SelectedIncident = vm.Incidents[0];
        var reportRequest = await server.ReadRequestAsync();
        Assert.Equal("GetIncidentReport", reportRequest.GetProperty("type").GetString());
        await server.SendAsync(Reply(reportRequest, reportJson));
        await IpcClientTests.WaitUntilAsync(() => vm.Report is not null);
        return vm;
    }

    /// <summary>Lit la requête UserDecision, répond, puis répond au rechargement de la liste.</summary>
    private static async Task<JsonElement> AnswerDecisionAsync(FakeServer server, string resultsJson = "[]")
    {
        var request = await server.ReadRequestAsync();
        Assert.Equal("UserDecision", request.GetProperty("type").GetString());
        await server.SendAsync(Reply(request, resultsJson));

        var reload = await server.ReadRequestAsync();
        Assert.Equal("GetIncidents", reload.GetProperty("type").GetString());
        await server.SendAsync(Reply(reload, "[]"));
        return request;
    }

    [Fact]
    public async Task Load_fills_the_list()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = NewViewModel(client);

        var load = vm.LoadAsync();
        var request = await server.ReadRequestAsync();
        Assert.Equal("GetIncidents", request.GetProperty("type").GetString());
        await server.SendAsync(Reply(request, OneIncident));
        await load;

        Assert.Single(vm.Incidents);
        Assert.Equal(55, vm.Incidents[0].RiskScore);
        Assert.Equal("a.exe", vm.Incidents[0].Label);
        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task Load_with_no_incident_shows_the_empty_state()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = NewViewModel(client);

        var load = vm.LoadAsync();
        var request = await server.ReadRequestAsync();
        await server.SendAsync(Reply(request, "[]"));
        await load;

        Assert.Empty(vm.Incidents);
        Assert.True(vm.IsEmpty);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Load_error_shows_the_reason()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = NewViewModel(client);

        var load = vm.LoadAsync();
        var request = await server.ReadRequestAsync();
        await server.SendAsync(ReplyError(request, "unknown_type"));
        await load;

        Assert.Contains("unknown_type", vm.ErrorMessage);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Selecting_an_incident_loads_its_report()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var vm = await OpenIncidentAsync(server, client);

        Assert.Equal(55, vm.Report!.Decision.RiskScore);
        Assert.Equal("D07-AUTORUN", vm.Report.Findings[0].RuleId);
        Assert.Equal("Medium", vm.Report.Findings[0].SeverityText);
        Assert.True(vm.ApproveCommand.CanExecute(null));
        Assert.True(vm.TerminateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Chronology_lists_events_from_oldest_to_newest()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var vm = await OpenIncidentAsync(server, client, ReportWithEvents);

        var events = vm.Report!.Chronology.ToList();
        Assert.Equal(new[] { "ProcessStarted", "ConnectionOpened" }, events.Select(e => e.Kind));
        Assert.Contains("ProcessStarted", events[0].Line);
        Assert.Contains("a.exe", events[0].Line);
    }

    [Fact]
    public async Task Report_without_events_has_an_empty_chronology()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var vm = await OpenIncidentAsync(server, client);   // ReportWithPid n'a pas d'événements

        Assert.Empty(vm.Report!.Chronology);
    }

    [Fact]
    public async Task Approve_sends_UserDecision_approved()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = await OpenIncidentAsync(server, client);

        var task = vm.ApproveCommand.ExecuteAsync(null);
        var request = await AnswerDecisionAsync(server,
            """[{"success":true,"message":"Fichier mis en quarantaine","reversible":true}]""");
        await task.WaitAsync(TimeSpan.FromSeconds(5));

        var payload = request.GetProperty("payload");
        Assert.Equal(Id1, payload.GetProperty("incidentId").GetString());
        Assert.True(payload.GetProperty("approved").GetBoolean());
        Assert.False(payload.GetProperty("terminateProcess").GetBoolean());
        Assert.Equal("Fichier mis en quarantaine", vm.ActionMessage);
    }

    [Fact]
    public async Task Refuse_sends_UserDecision_not_approved()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = await OpenIncidentAsync(server, client);

        var task = vm.RefuseCommand.ExecuteAsync(null);
        var request = await AnswerDecisionAsync(server);
        await task.WaitAsync(TimeSpan.FromSeconds(5));

        var payload = request.GetProperty("payload");
        Assert.False(payload.GetProperty("approved").GetBoolean());
        Assert.False(payload.GetProperty("terminateProcess").GetBoolean());
        Assert.Equal("Refus enregistré.", vm.ActionMessage);
    }

    [Fact]
    public async Task Terminate_declined_sends_nothing()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = await OpenIncidentAsync(server, client);
        vm.ConfirmTerminate = _ => false;

        await vm.TerminateCommand.ExecuteAsync(null);   // l'utilisateur dit non : rien ne part

        // La première requête reçue par le service doit être le refus qui suit, pas un arrêt.
        var task = vm.RefuseCommand.ExecuteAsync(null);
        var request = await AnswerDecisionAsync(server);
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(request.GetProperty("payload").GetProperty("approved").GetBoolean());
    }

    [Fact]
    public async Task Terminate_confirmed_sends_terminateProcess()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = await OpenIncidentAsync(server, client);
        vm.ConfirmTerminate = _ => true;

        var task = vm.TerminateCommand.ExecuteAsync(null);
        var request = await AnswerDecisionAsync(server);
        await task.WaitAsync(TimeSpan.FromSeconds(5));

        var payload = request.GetProperty("payload");
        Assert.True(payload.GetProperty("approved").GetBoolean());
        Assert.True(payload.GetProperty("terminateProcess").GetBoolean());
    }

    [Fact]
    public async Task Terminate_is_disabled_without_a_process_id()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var vm = await OpenIncidentAsync(server, client, ReportWithoutPid);

        Assert.True(vm.ApproveCommand.CanExecute(null));
        Assert.False(vm.TerminateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Incident_notification_triggers_a_refresh()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        _ = NewViewModel(client);

        await server.SendAsync("""{"type":"IncidentUpdated","payload":{}}""");

        var request = await server.ReadRequestAsync();
        Assert.Equal("GetIncidents", request.GetProperty("type").GetString());
        await server.SendAsync(Reply(request, "[]"));
    }

    [Fact]
    public async Task Filter_keeps_only_matching_scores()
    {
        var (server, client) = await IpcClientTests.ConnectAsync();
        await using var _s = server;
        await using var _c = client;
        var vm = NewViewModel(client);

        var load = vm.LoadAsync();
        var request = await server.ReadRequestAsync();
        await server.SendAsync(Reply(request, """
            [{"id":"11111111-1111-1111-1111-111111111111","openedAt":"2026-11-30T10:00:00+00:00","updatedAt":"2026-11-30T10:05:00+00:00","status":"Open","riskScore":80,"subjectPath":"C:/a.exe","subjectPid":1},
             {"id":"22222222-2222-2222-2222-222222222222","openedAt":"2026-11-30T10:00:00+00:00","updatedAt":"2026-11-30T10:04:00+00:00","status":"Open","riskScore":20,"subjectPath":"C:/b.exe","subjectPid":2}]
            """));
        await load;
        Assert.Equal(2, vm.Incidents.Count);

        vm.SelectedFilter = "Élevé (70 et plus)";
        Assert.Single(vm.Incidents);
        Assert.Equal(80, vm.Incidents[0].RiskScore);

        vm.SelectedFilter = "Faible (moins de 40)";
        Assert.Single(vm.Incidents);
        Assert.Equal(20, vm.Incidents[0].RiskScore);

        vm.SelectedFilter = "Moyen (40 à 69)";
        Assert.Empty(vm.Incidents);
        Assert.True(vm.NoMatch);
        Assert.False(vm.IsEmpty);

        vm.SelectedFilter = "Tous";
        Assert.Equal(2, vm.Incidents.Count);
    }
}

public class ConfirmationViewModelTests
{
    [Fact]
    public void Actions_are_shown_with_readable_labels()
    {
        var actions = new List<JsonElement>
        {
            JsonDocument.Parse("\"QuarantineFile\"").RootElement.Clone(),
            JsonDocument.Parse("\"SuspendProcess\"").RootElement.Clone()
        };
        var request = new ConfirmationRequestDto(Guid.NewGuid(), 55, "explication", actions);

        var vm = new ConfirmationViewModel(request);

        Assert.Equal(55, vm.RiskScore);
        Assert.Equal(new[] { "Mettre le fichier en quarantaine", "Suspendre le processus" }, vm.Actions);
    }
}
using System.Security.Cryptography;
using System.Text.Json;
using JArvIs.Core.Bus;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Response.Safety;
using JArvIs.Service.Ipc;
using JArvIs.Service.Orchestration;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using DecisionModel = JArvIs.Core.Models.Decision;

namespace JArvIs.Tests.Service;

public class ResponseOrchestratorTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class FakeNotifier : IIpcNotifier
    {
        public List<(string Type, object? Payload)> Notifications { get; } = new();

        public Task NotifyAsync(string type, object? payload, CancellationToken ct = default)
        {
            Notifications.Add((type, payload));
            return Task.CompletedTask;
        }

        public IReadOnlyList<T> Payloads<T>(string type) =>
            Notifications.Where(n => n.Type == type).Select(n => Assert.IsType<T>(n.Payload)).ToList();
    }

    private sealed class FakeProcessStartTimeProvider : IProcessStartTimeProvider
    {
        public DateTimeOffset? Start { get; set; } = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

        public DateTimeOffset? GetStartTimeUtc(int processId) => Start;
    }

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;
        private readonly TempRoot _root = new();

        public Rig(TempDatabase temp)
        {
            _temp = temp;
            Paths = new JArvIsPaths(_root.Path);
            Paths.EnsureCreated(applyPermissions: false);

            Time = new ManualTimeProvider();
            Recent = new RecentEvents();
            Incidents = new IncidentRepository(temp.Db, Time);
            Pending = new PendingConfirmationRepository(temp.Db, Time);
            Feedback = new FeedbackRepository(temp.Db);
            Responder = new FakeResponder();
            Starts = new FakeProcessStartTimeProvider();
            Notifier = new FakeNotifier();
            Evidence = new EvidenceWriter(Incidents, Paths, Time, NullLogger<EvidenceWriter>.Instance);
            Orchestrator = new ResponseOrchestrator(Responder, Incidents, Pending, Feedback, Recent, Starts,
                Notifier, Evidence, Time, NullLogger<ResponseOrchestrator>.Instance);
        }

        public JArvIsPaths Paths { get; }
        public ManualTimeProvider Time { get; }
        public RecentEvents Recent { get; }
        public IncidentRepository Incidents { get; }
        public PendingConfirmationRepository Pending { get; }
        public FeedbackRepository Feedback { get; }
        public FakeResponder Responder { get; }
        public FakeProcessStartTimeProvider Starts { get; }
        public FakeNotifier Notifier { get; }
        public EvidenceWriter Evidence { get; }
        public ResponseOrchestrator Orchestrator { get; }

        public async Task<Incident> SeedAsync(string? path, int? pid, string? remoteAddress = null,
            DecisionModel? decision = null, string status = IncidentStatus.Open, int score = 0)
        {
            var securityEvent = new SecurityEvent(Guid.NewGuid(), Time.GetUtcNow(), "Test.Source",
                remoteAddress is null ? "ProcessStarted" : "ConnectionOpened", pid, path, null,
                remoteAddress is null
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { ["RemoteAddress"] = remoteAddress });

            var finding = new Finding(Guid.NewGuid(), securityEvent.Id, "D01-TEST", Severity.Critical, 1.0, "test");
            var incident = new Incident(Guid.NewGuid(), Time.GetUtcNow(), new[] { securityEvent.Id },
                new[] { finding.Id }, path, pid);

            Recent.Add(securityEvent);
            await Incidents.UpsertAsync(incident, score, status,
                decision is null ? null : StorageJson.Serialize(decision), Ct);
            await Incidents.AddEventAsync(securityEvent, Ct);
            await Incidents.AddFindingAsync(finding, incident.Id, Ct);
            return incident;
        }

        public void Dispose()
        {
            _temp.Dispose();
            _root.Dispose();
        }
    }

    private static async Task<Rig> NewRigAsync() => new(await TestStorage.CreateMigratedAsync());

    private static DecisionModel DecisionFor(Guid incidentId, int score, bool confirmation,
        params ActionKind[] actions) =>
        new(incidentId, score, actions, confirmation, $"Score {score} : décision de test.");

    private static DecisionResult Result(Incident incident, DecisionModel decision) =>
        new(incident, Array.Empty<Finding>(), decision);

    [Fact]
    public async Task AutoActions_AreExecutedInOrder_Notified_AndEvidenceWritten()
    {
        using var rig = await NewRigAsync();
        var file = Path.Combine(rig.Paths.Root, "evil.exe");
        await File.WriteAllTextAsync(file, "EICAR texte de test", Ct);

        var incident = await rig.SeedAsync(file, 1234, remoteAddress: "203.0.113.50");
        var decision = DecisionFor(incident.Id, 85, false,
            ActionKind.SuspendProcess, ActionKind.BlockConnection, ActionKind.QuarantineFile);

        await rig.Orchestrator.HandleDecisionAsync(Result(incident, decision), Ct);

        Assert.Collection(rig.Responder.Requests,
            request =>
            {
                Assert.Equal(ActionKind.SuspendProcess, request.Kind);
                Assert.False(request.ConfirmedByUser);
                Assert.True(ProcessTarget.TryParse(request.Target, out var pid, out var start));
                Assert.Equal(1234, pid);
                Assert.NotNull(start);
            },
            request =>
            {
                Assert.Equal(ActionKind.BlockConnection, request.Kind);
                Assert.Equal("203.0.113.50", request.Target);
            },
            request =>
            {
                Assert.Equal(ActionKind.QuarantineFile, request.Kind);
                Assert.Equal(file, request.Target);
            });

        Assert.Equal(3, rig.Notifier.Payloads<ActionExecutedNotification>("ActionExecuted").Count);
        var opened = Assert.Single(rig.Notifier.Payloads<IncidentNotification>("IncidentOpened"));
        Assert.Equal(85, opened.RiskScore);
        Assert.Equal(IncidentStatus.Contained, opened.Status);
        Assert.Equal("Menace", Assert.Single(rig.Notifier.Payloads<StatusChangedNotification>("StatusChanged")).State);

        var evidencePath = rig.Evidence.GetPath(incident.Id);
        Assert.True(File.Exists(evidencePath));

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(evidencePath, Ct));
        var root = document.RootElement;
        Assert.Equal(incident.Id.ToString(), root.GetProperty("incidentId").GetString());
        Assert.Equal(incident.Id.ToString(),
            root.GetProperty("report").GetProperty("incident").GetProperty("id").GetString());
        Assert.Equal(64, root.GetProperty("reportSha256").GetString()!.Length);

        var expected = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file, Ct))).ToLowerInvariant();
        Assert.Equal(expected, root.GetProperty("fileSha256").GetProperty(file).GetString());
    }

    [Fact]
    public async Task ConfirmationRequired_AddsPending_NotifiesWithoutExecuting_AndWritesNoEvidence()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(@"C:\Users\bob\evil.exe", 1234);
        var decision = DecisionFor(incident.Id, 75, true, ActionKind.AskUser, ActionKind.QuarantineFile);

        await rig.Orchestrator.HandleDecisionAsync(Result(incident, decision), Ct);

        Assert.Empty(rig.Responder.Requests);
        Assert.Equal(incident.Id, Assert.Single(await rig.Pending.ListPendingAsync(Ct)).IncidentId);
        Assert.False(File.Exists(rig.Evidence.GetPath(incident.Id)));

        var confirmation = Assert.Single(rig.Notifier.Payloads<ConfirmationRequiredNotification>("ConfirmationRequired"));
        Assert.Equal(75, confirmation.RiskScore);
        Assert.Equal(new[] { "QuarantineFile" }, confirmation.ProposedActions);

        var opened = Assert.Single(rig.Notifier.Payloads<IncidentNotification>("IncidentOpened"));
        Assert.Equal(IncidentStatus.Pending, opened.Status);
        Assert.Equal(IncidentStatus.Pending, (await rig.Incidents.GetAsync(incident.Id, Ct))!.Status);
    }

    [Fact]
    public async Task ObserveOnly_DoesNothing()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(null, null);
        var decision = DecisionFor(incident.Id, 10, false, ActionKind.Observe);

        await rig.Orchestrator.HandleDecisionAsync(Result(incident, decision), Ct);

        Assert.Empty(rig.Responder.Requests);
        Assert.Empty(rig.Notifier.Notifications);
        Assert.False(File.Exists(rig.Evidence.GetPath(incident.Id)));
    }

    [Fact]
    public async Task ApprovedUserDecision_ExecutesWithConfirmation_AndMarksContained()
    {
        using var rig = await NewRigAsync();
        var file = Path.Combine(rig.Paths.Root, "evil.exe");
        await File.WriteAllTextAsync(file, "EICAR texte de test", Ct);

        var incident = await rig.SeedAsync(file, 1234);
        var decision = DecisionFor(incident.Id, 85, true, ActionKind.AskUser, ActionKind.QuarantineFile);
        await rig.Orchestrator.HandleDecisionAsync(Result(incident, decision), Ct);
        rig.Notifier.Notifications.Clear();

        var results = await rig.Orchestrator.HandleUserDecisionAsync(
            new UserDecisionRequest(incident.Id, Approved: true, TerminateProcess: false), Ct);

        var request = Assert.Single(rig.Responder.Requests);
        Assert.Equal(ActionKind.QuarantineFile, request.Kind);
        Assert.True(request.ConfirmedByUser);
        Assert.True(Assert.Single(results).Success);

        Assert.Empty(await rig.Pending.ListPendingAsync(Ct));
        Assert.Equal(IncidentStatus.Contained, (await rig.Incidents.GetAsync(incident.Id, Ct))!.Status);
        Assert.Empty(await rig.Feedback.ListAsync(null, Ct));

        Assert.Single(rig.Notifier.Payloads<ActionExecutedNotification>("ActionExecuted"));
        var updated = Assert.Single(rig.Notifier.Payloads<IncidentNotification>("IncidentUpdated"));
        Assert.Equal(IncidentStatus.Contained, updated.Status);
        Assert.True(File.Exists(rig.Evidence.GetPath(incident.Id)));
    }

    [Fact]
    public async Task ApprovedUserDecision_WithTerminateProcess_AddsTheKillAfterTheOtherActions()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(null, 1234);
        var decision = DecisionFor(incident.Id, 85, true, ActionKind.AskUser, ActionKind.SuspendProcess);
        await rig.Orchestrator.HandleDecisionAsync(Result(incident, decision), Ct);
        rig.Responder.Requests.Clear();

        var results = await rig.Orchestrator.HandleUserDecisionAsync(
            new UserDecisionRequest(incident.Id, Approved: true, TerminateProcess: true), Ct);

        Assert.Collection(rig.Responder.Requests,
            request =>
            {
                Assert.Equal(ActionKind.SuspendProcess, request.Kind);
                Assert.True(request.ConfirmedByUser);
            },
            request =>
            {
                Assert.Equal(ActionKind.TerminateProcess, request.Kind);
                Assert.True(request.ConfirmedByUser);
                Assert.StartsWith("pid:1234;", request.Target);
            });
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task RefusedUserDecision_DismissesTheIncident_AndFeedsFalsePositive()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(@"C:\Users\bob\evil.exe", 1234);
        var decision = DecisionFor(incident.Id, 75, true, ActionKind.AskUser, ActionKind.QuarantineFile);
        await rig.Orchestrator.HandleDecisionAsync(Result(incident, decision), Ct);
        rig.Notifier.Notifications.Clear();

        var results = await rig.Orchestrator.HandleUserDecisionAsync(
            new UserDecisionRequest(incident.Id, Approved: false, TerminateProcess: null), Ct);

        Assert.Empty(results);
        Assert.Empty(rig.Responder.Requests);
        Assert.Empty(await rig.Pending.ListPendingAsync(Ct));
        Assert.Equal(IncidentStatus.Dismissed, (await rig.Incidents.GetAsync(incident.Id, Ct))!.Status);

        var feedback = Assert.Single(await rig.Feedback.ListAsync(null, Ct));
        Assert.Equal(FeedbackVerdict.FalsePositive, feedback.Verdict);
        Assert.Equal(incident.Id, feedback.IncidentId);

        var updated = Assert.Single(rig.Notifier.Payloads<IncidentNotification>("IncidentUpdated"));
        Assert.Equal(IncidentStatus.Dismissed, updated.Status);
        Assert.Equal("Protégé", Assert.Single(rig.Notifier.Payloads<StatusChangedNotification>("StatusChanged")).State);
    }

    [Fact]
    public async Task StatusChanged_FollowsTheAgreedRule_AndOnlyNotifiesOnChange()
    {
        using var rig = await NewRigAsync();
        var low = await rig.SeedAsync(null, null);
        var lowDecision = DecisionFor(low.Id, 50, false, ActionKind.QuarantineFile);

        await rig.Orchestrator.HandleDecisionAsync(Result(low, lowDecision), Ct);
        await rig.Incidents.UpsertAsync(low, 50, IncidentStatus.Dismissed, StorageJson.Serialize(lowDecision), Ct);

        var high = await rig.SeedAsync(null, null);
        var highDecision = DecisionFor(high.Id, 80, true, ActionKind.AskUser);
        await rig.Orchestrator.HandleDecisionAsync(Result(high, highDecision), Ct);
        await rig.Orchestrator.HandleUserDecisionAsync(
            new UserDecisionRequest(high.Id, Approved: false, TerminateProcess: null), Ct);

        var states = rig.Notifier.Payloads<StatusChangedNotification>("StatusChanged")
            .Select(notification => notification.State).ToList();
        Assert.Equal(new[] { "Attention", "Menace", "Protégé" }, states);
    }

    [Fact]
    public async Task UserDecisionWithoutPendingConfirmation_ReturnsAFailure_AndExecutesNothing()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(@"C:\Users\bob\evil.exe", 1234);

        var results = await rig.Orchestrator.HandleUserDecisionAsync(
            new UserDecisionRequest(incident.Id, Approved: true, TerminateProcess: null), Ct);

        var failure = Assert.Single(results);
        Assert.False(failure.Success);
        Assert.Contains("confirmation", failure.Message);
        Assert.Empty(rig.Responder.Requests);
    }

    [Fact]
    public async Task ResponseIpcHandler_UserDecision_IsAdminOnly_AndDelegatesToTheOrchestrator()
    {
        using var rig = await NewRigAsync();
        var handler = new ResponseIpcHandler(rig.Orchestrator);

        Assert.True(handler.RequiresAdmin("UserDecision"));

        var unknown = Guid.NewGuid();
        var result = await handler.HandleAsync("UserDecision",
            TestJson.Parse($"{{\"incidentId\":\"{unknown}\",\"approved\":true}}"), Ct);

        var results = Assert.IsAssignableFrom<IReadOnlyList<ActionResult>>(result);
        Assert.False(Assert.Single(results).Success);
    }
}

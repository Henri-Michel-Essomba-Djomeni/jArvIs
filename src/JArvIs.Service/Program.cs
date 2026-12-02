using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Decision;
using JArvIs.Detection;
using JArvIs.Intelligence;
using JArvIs.Learning;
using JArvIs.Response;
using JArvIs.Sensors;
using JArvIs.Service;
using JArvIs.Service.Ipc;
using JArvIs.Service.Orchestration;
using JArvIs.Service.Workers;
using JArvIs.Core.Ipc;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "jArvIs");

builder.Services.AddJArvIsCore();
builder.Services.AddJArvIsSensors();
builder.Services.AddJArvIsDetection();
builder.Services.AddJArvIsIntelligence();
builder.Services.AddJArvIsDecision();
builder.Services.AddJArvIsResponse();
builder.Services.AddJArvIsLearning();

// Hôte : état du service, aiguillage IPC et gestionnaires du Pilier A.
builder.Services.AddSingleton<ServiceStatus>();
builder.Services.AddSingleton<IpcDispatcher>();
builder.Services.AddSingleton<IIpcHandler, CoreIpcHandler>();
builder.Services.AddSingleton<IIpcHandler, IncidentIpcHandler>();
builder.Services.AddSingleton<IIpcHandler, QuarantineIpcHandler>();
builder.Services.AddSingleton<IIpcHandler, ConfigIpcHandler>();
builder.Services.AddSingleton<IIpcHandler, ResponseIpcHandler>();
#if DEBUG
builder.Services.AddSingleton<IIpcHandler, JArvIs.Service.Debug.DebugIpcHandler>();
#endif

builder.Services.AddSingleton<IpcBroadcaster>();
builder.Services.AddSingleton<IIpcNotifier>(sp => sp.GetRequiredService<IpcBroadcaster>());

// Orchestration de la réponse (11.7).
builder.Services.AddSingleton<IProcessStartTimeProvider, SystemProcessStartTimeProvider>();
builder.Services.AddSingleton<EvidenceWriter>();
builder.Services.AddSingleton<ResponseOrchestrator>();

builder.Services.AddHostedService<SensorHost>();
builder.Services.AddHostedService<EventDispatcher>();
builder.Services.AddHostedService<CorrelationWorker>();
builder.Services.AddHostedService<DecisionWorker>();
builder.Services.AddHostedService<ResponseWorker>();
builder.Services.AddHostedService<IpcServer>();
builder.Services.AddHostedService<MaintenanceWorker>();
builder.Services.AddHostedService<LlmWarmupWorker>();

var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("JArvIs.Service");

// Le stockage doit exister avant que les workers démarrent.
try
{
    host.Services.GetRequiredService<JArvIsPaths>().EnsureCreated();
}
catch (UnauthorizedAccessException ex)
{
    logger.LogCritical(ex, "Droits insuffisants pour préparer les dossiers de données : lancer en administrateur.");
    return 1;
}

await host.Services.GetRequiredService<Migrator>().MigrateAsync(CancellationToken.None);
await host.Services.GetRequiredService<IJournal>().AppendAsync(
    new JournalEntry(Guid.NewGuid(), DateTimeOffset.UtcNow, "Info", "Service",
        "Démarrage du service jArvIs", null, null),
    CancellationToken.None);

await host.RunAsync();
return 0;
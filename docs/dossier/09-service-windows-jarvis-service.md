# 9. Service Windows: JArvIs.Service

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier A.** Branche: `feature/service-hote-windows`. Livraison: fin du Jour 1 (squelette qui démarre), complété au Jour 2.

## 9.1 Rôle

Le service est le chef d'orchestre. Il démarre les capteurs, fait circuler les événements dans le pipeline, applique les décisions et répond à l'interface par un tube nommé. **Il ne contient aucune logique de détection**: celle-ci vit dans les projets des autres piliers.

## 9.2 Règle d'enregistrement (évite les conflits Git)

Chaque projet expose une méthode d'extension dans un fichier `ServiceRegistration.cs` à sa racine: `AddJArvIsSensors`, `AddJArvIsDetection`, `AddJArvIsIntelligence`, `AddJArvIsDecision`, `AddJArvIsResponse`, `AddJArvIsLearning`. Chaque pilier ajoute ses enregistrements **dans son propre projet**. `Program.cs` n'appelle que ces méthodes, donc personne ne le modifie après le Jour 1.

```text
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "jArvIs");
builder.Services.AddJArvIsCore();
builder.Services.AddJArvIsSensors();
builder.Services.AddJArvIsDetection();
builder.Services.AddJArvIsIntelligence();
builder.Services.AddJArvIsDecision();
builder.Services.AddJArvIsResponse();
builder.Services.AddJArvIsLearning();
builder.Services.AddHostedService<SensorHost>();
builder.Services.AddHostedService<EventDispatcher>();
builder.Services.AddHostedService<CorrelationWorker>();
builder.Services.AddHostedService<DecisionWorker>();
builder.Services.AddHostedService<ResponseWorker>();
builder.Services.AddHostedService<IpcServer>();
builder.Services.AddHostedService<MaintenanceWorker>();
builder.Build().Run();
```

Paquet NuGet à ajouter: `dotnet add src/JArvIs.Service package` `Microsoft.Extensions.Hosting.WindowsServices.`

## 9.3 Services hébergés

| Classe | Fichier (dans JArvIs.Service/Workers/) | Rôle |
| --- | --- | --- |
| SensorHost | SensorHost.cs | Démarre tous les ISensor dont le module est activé, les arrête à la fermeture |
| EventDispatcher | EventDispatcher.cs | Lit EventBus.Events, ajoute à RecentEvents, journalise les événements notables, envoie chaque événement à tous les IDetector pour lesquels Handles est vrai, écrit les Finding dans EventBus.Findings |
| CorrelationWorker | CorrelationWorker.cs | Lit Findings, appelle ICorrelator.Correlate, écrit les Incident dans Incidents |
| DecisionWorker | DecisionWorker.cs | Lit Incidents, rassemble les findings de l'incident, appelle IDecisionEngine.Decide, écrit dans Decisions, journalise |
| ResponseWorker | ResponseWorker.cs | Lit Decisions. Exécute via IResponder les actions autorisées. Si RequiresUserConfirmation, enregistre la demande et envoie ConfirmationRequired à l'interface |
| IpcServer | IpcServer.cs | Tube nommé jarvis-ipc (9.4) |
| MaintenanceWorker | MaintenanceWorker.cs | Une fois par heure: purge de la base (30 jours), rotation des logs. Une fois par jour: lance l'audit D08 |

Un détecteur qui lève une exception est ignoré pour cet événement: l'erreur est journalisée, le répartiteur continue. Un détecteur dont ModuleCode est désactivé n'est pas appelé.

## 9.4 Tube nommé et protocole

- Nom: `jarvis-ipc`. Un client = une connexion ouverte pour toute la session.
- Format: **une ligne de JSON par message** (JSON Lines, encodage UTF-8, `System.Text.Json`, noms en camelCase).
- Enveloppe: `{ "type": "GetStatus", "id": "<guid>", "payload": {... } }`. La réponse reprend le même `id`. Les notifications du service n'ont pas d' `id`.
- Les types de messages sont des `record` dans `JArvIs.Core/Ipc/IpcMessages.cs`. Le Pilier A définit l'enveloppe et les messages de base; chaque pilier ajoute les siens dans son propre fichier `Ipc/<Domaine>Messages.cs`.

| Sens | Type | Réservé aux administrateurs |
| --- | --- | --- |
| UI → service | GetStatus, GetIncidents, GetIncidentReport, GetJournal, GetQuarantine, GetModules, RunAudit, ScanPath, AnalyzeEmail, CheckUrl, AskAssistant | non |
| UI → service | UserDecision, RestoreQuarantine, SetModule, SetAutonomy, RecoveryVerify, RecoveryEnroll | oui |
| service → UI | IncidentOpened, IncidentUpdated, ActionExecuted, ConfirmationRequired, StatusChanged | (notifications) |

Création du tube avec droits explicites:

```text
var security = new PipeSecurity();
security.AddAccessRule(new PipeAccessRule(
    new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
    PipeAccessRights.ReadWrite, AccessControlType.Allow));
security.AddAccessRule(new PipeAccessRule(
    new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
    PipeAccessRights.FullControl, AccessControlType.Allow));
var pipe = NamedPipeServerStreamAcl.Create(
    "jarvis-ipc", PipeDirection.InOut,
NamedPipeServerStream.MaxAllowedServerInstances,
    PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
```

Pour les messages réservés aux administrateurs, le service vérifie l'identité de l'appelant:

```text
bool isAdmin = false;
pipe.RunAsClient(() =>
{
    using var identity = WindowsIdentity.GetCurrent();
    isAdmin = new
WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
});
```

Si `isAdmin` est faux, réponse `{ "error": "admin_required" }`. **Conséquence pour l'équipe:** pour tester les actions sensibles, l'interface se lance « en tant qu'administrateur ».

**Aiguillage des messages.** `IpcServer` reçoit tous les `IIpcHandler` enregistrés (`IEnumerable<IIpcHandler>`), les indexe par `MessageTypes` et appelle le bon gestionnaire. Si `RequiresAdmin` est vrai et que l'appelant n'est pas administrateur: réponse `admin_required`. Type inconnu: `{ "error": "unknown_type" }`. Exception dans un gestionnaire: `{ "error": "internal" }` et une entrée de journal. Le résultat retourné par `HandleAsync` est sérialisé dans le champ `payload` de la réponse. Les gestionnaires du Pilier A (`GetStatus`, `GetIncidents`, `GetIncidentReport`, `GetJournal`, `GetQuarantine`, `GetModules`, `UserDecision`, `RestoreQuarantine`, `SetModule`, `SetAutonomy`) vivent dans `JArvIs.Service/Ipc/CoreIpcHandler.cs`. Les autres gestionnaires sont attribués dans l'annexe F.

## 9.5 Étapes

1. Branche `feature/service-hote-windows` depuis `develop`.
2. Ajouter le paquet NuGet du 9.2 et le fichier `Program.cs` du 9.2. Supprimer le `Worker.cs` généré par le modèle.
3. Dans chaque projet des autres piliers, le Pilier A crée un `ServiceRegistration.cs` **vide** (une méthode qui ne fait rien) pour que `Program.cs` compile dès le début. Les autres piliers le remplissent ensuite.
4. Écrire les sept classes du 9.3; au Jour 1, `CorrelationWorker`, `DecisionWorker` et `ResponseWorker` peuvent se contenter de lire leur canal et de journaliser. Ils se complètent au Jour 2 dès que les moteurs existent.
5. Écrire `IpcServer` avec `GetStatus` seulement (renvoie version, heure de démarrage, nombre d'événements traités, `DroppedEvents`). Les autres messages s'ajoutent au fil des domaines.
6. Vérifier en console, **terminal ouvert en administrateur**: `dotnet run --project` `src/JArvIs.Service`. Le service doit démarrer, créer `%ProgramData%\jArvIs\` et rester vivant.
7. Vérifier en vrai service, **dans la machine virtuelle**:

```text
dotnet publish src/JArvIs.Service -c Release -r win-x64 --self-contained
false -o publish/service
sc.exe create jArvIs binPath= "C:\jarvis\service\JArvIs.Service.exe" start=
auto DisplayName= "jArvIs Agent"
sc.exe start jArvIs
```

Retrait: `sc.exe stop jArvIs` puis `sc.exe delete jArvIs`. L'espace après chaque = est obligatoire.

## 9.6 Tests et critères « Terminé »

- Test d'intégration: un faux capteur publie un événement; un faux détecteur le reçoit et produit un `Finding`; le `Finding` arrive dans `EventBus.Findings`;
- Un détecteur qui lève une exception ne bloque pas les autres;
- Un client de test envoie `GetStatus` sur le tube et reçoit la réponse;
- **Terminé** quand le service tourne en console et en service Windows dans la VM, que `GetStatus` répond, et que tous les `ServiceRegistration.cs` existent.

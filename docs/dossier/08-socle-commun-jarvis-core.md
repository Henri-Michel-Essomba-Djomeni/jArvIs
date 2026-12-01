# 8. Socle commun: JArvIs.Core

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

> Partie 2: Socle et moteurs

**Pilier A.** Branches: `feature/core-contrats` puis `feature/core-bus-evenements`. **À livrer dans les premières heures du Jour 1**, car les quatre autres piliers attendent ces types.

## 8.1 Conventions de code (valables dans tout le projet)

- Nullable activé et usings implicites (valeurs par défaut des modèles.NET). Zéro avertissement du compilateur au moment de fusionner une branche.
- Espaces de noms = nom du projet + sous-dossier, en syntaxe « file-scoped »:

```text
namespace JArvIs.Core.Models; .
```

- Un type public par fichier, le nom du fichier est le nom du type.
- Méthodes asynchrones: suffixe `Async`, `CancellationToken` en dernier paramètre, jamais `.Result` ni `.Wait()`.
- Journalisation par `ILogger<T>` injecté. `Console.WriteLine` est interdit hors des outils de test.
- **Un capteur ou un détecteur ne doit jamais faire tomber le service**: tout le corps est entouré d'un `try/catch` qui journalise et continue.
- Aucun état statique modifiable. Aucun chemin écrit en dur: on passe par `JArvIsPaths`.
- Dates et heures toujours en UTC (`DateTimeOffset.UtcNow`). L'heure locale n'existe que dans l'interface.
- Textes montrés à l'utilisateur en français. Identifiants techniques (`RuleId`, noms de classes, de fichiers, de branches) en anglais ou français sans accents.
- Commentaires écrits naturellement, pour expliquer le pourquoi et non répéter le code.
- Un fichier de tests par classe: `NomDeLaClasseTests.cs`, rangé dans `tests/JArvIs.Tests/<Projet>/.`

## 8.2 Dossiers de données du programme

Tout est sous `%ProgramData%\jArvIs\`. La classe `JArvIsPaths` expose chaque dossier et crée ce qui manque au démarrage du service.

| Propriété de JArvIsPaths | Dossier | Contenu | Droits |
| --- | --- | --- | --- |
| Root | %ProgramData%\jArvIs | racine | Administrateurs et SYSTEM: contrôle total |
| Logs | logs | fichiers journaux texte | Utilisateurs: lecture |
| Db | db | jarvis.db (SQLite) | Administrateurs et SYSTEM |
| Quarantine | quarantine | fichiers isolés | SYSTEM et Administrateurs uniquement |
| Rules | rules | règles, listes de hash, listes de domaines | Utilisateurs: lecture |
| Config | config | autonomy.json, modules.json | Administrateurs: écriture |
| Inbox | inbox | emails à analyser (D04) | Utilisateurs: écriture |

Les droits se posent avec `DirectoryInfo.SetAccessControl` et `DirectorySecurity` (espace de noms `System.Security.AccessControl`).

## 8.3 Arborescence de JArvIs.Core

```text
JArvIs.Core/
├─ Models/        Severity, SecurityEvent, Finding, Incident, ActionKind,
Decision,
│                 AutonomyConfig, ResponseRequest, ActionResult,
IncidentReport,
│                 JournalEntry, JournalQuery, RuleMatch, DecisionResult
├─ Contracts/     IEventPublisher, IModuleSwitch, ISensor, IDetector,
IRuleEngine,
│                 ICorrelator, IDecisionEngine, IResponder, IExplainer,
IJournal, IIpcHandler
├─ Bus/           EventBus, RecentEvents
├─ Ipc/           messages échangés avec l'interface (chapitre 9)
├─ Storage/       base SQLite et journal (chapitre 12)
├─ Paths/         JArvIsPaths
└─ ServiceRegistration.cs   méthode AddJArvIsCore(this IServiceCollection)
```

## 8.4 Types complémentaires (à ajouter à ceux du 4.3)

Fichiers dans `Models/`, un fichier par type.

```text
public sealed record AutonomyConfig(
    int ObserveBelow = 40,       // en dessous : on observe seulement
    int AutoActFrom = 70,        // à partir de là : action automatique si
réversible
    bool AllowAutoActions = true);
public sealed record ResponseRequest(
    Guid IncidentId, ActionKind Kind, string Target, string Reason, bool
ConfirmedByUser);
public sealed record ActionResult(
    Guid ActionId, bool Success, string Message, bool Reversible);
public sealed record DecisionResult(
    Incident Incident, IReadOnlyList<Finding> Findings, Decision Decision);
public sealed record IncidentReport(
    Incident Incident, IReadOnlyList<SecurityEvent> Events,
IReadOnlyList<Finding> Findings,
    Decision Decision, IReadOnlyList<ActionResult> Actions);
public sealed record JournalEntry(
    Guid Id, DateTimeOffset Timestamp, string Level, string Category,
    string Message, Guid? IncidentId, string? DataJson);
public sealed record JournalQuery(
    DateTimeOffset? Since = null, string? Category = null, Guid? IncidentId =
null, int Limit = 200);
public sealed record RuleMatch(string RuleId, string Description, Severity
Severity);
```

## 8.5 Interfaces

Fichiers dans `Contracts/`. Ce sont les prises sur lesquelles chaque pilier branche son travail.

```text
public interface IEventPublisher
{
    ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct
= default);
}
public interface IModuleSwitch
{
    bool IsEnabled(string moduleCode);   // "D01" à "D12", lu dans
modules.json
}
public interface ISensor
{
    string Name { get; }
    string ModuleCode { get; }
    Task StartAsync(IEventPublisher publisher, CancellationToken ct);
    Task StopAsync(CancellationToken ct);
}
public interface IDetector
{
    string Name { get; }
    string ModuleCode { get; }
    bool Handles(SecurityEvent securityEvent);
    Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent,
CancellationToken ct);
}
public interface IRuleEngine
{
    void LoadRules(string folder);
    IReadOnlyList<RuleMatch> ScanFile(string path);
    IReadOnlyList<RuleMatch> ScanBytes(ReadOnlyMemory<byte> data);
}
public interface ICorrelator
{
    // Retourne l'incident créé ou mis à jour par ce finding (même Id si
l'incident existe déjà).
    Incident? Correlate(Finding finding, SecurityEvent? triggeringEvent);
}
public interface IDecisionEngine
{
    Decision Decide(Incident incident, IReadOnlyList<Finding> findings,
AutonomyConfig config);
}
public interface IResponder
{
    Task<ActionResult> ExecuteAsync(ResponseRequest request,
CancellationToken ct);
    Task<ActionResult> UndoAsync(Guid actionId, CancellationToken ct);
}
public interface IExplainer
{
    Task<string> ExplainAsync(IncidentReport report, CancellationToken ct);
    Task<string> AnswerAsync(string question, IncidentReport? context,
CancellationToken ct);
}
public interface IJournal
{
    Task AppendAsync(JournalEntry entry, CancellationToken ct);
    Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery query,
CancellationToken ct);
}
```

Un dernier contrat, dans `Contracts/IIpcHandler.cs`, sert à répondre aux messages de l'interface (9.4). Chaque pilier qui répond à un message écrit une classe qui l'implémente.

```text
public interface IIpcHandler
{
    IReadOnlyCollection<string> MessageTypes { get; }   // ex. { "CheckUrl" }
    bool RequiresAdmin(string messageType);
    Task<object?> HandleAsync(string messageType, JsonElement payload,
CancellationToken ct);
}
```

`JsonElement` vient de `System.Text.Json`.

## 8.6 Bus d'événements et cache

**Règle de conception: un canal n'a qu'un seul lecteur.** Un `Channel` donne chaque élément à un lecteur, pas à tous. La diffusion à plusieurs détecteurs est donc faite par un répartiteur (`EventDispatcher`, chapitre 9), pas par le canal.

```text
public sealed class EventBus : IEventPublisher
{
    private long _dropped;
    public long DroppedEvents => Interlocked.Read(ref _dropped);
    public Channel<SecurityEvent> Events { get; }
    public Channel<Finding> Findings { get; } =
Channel.CreateUnbounded<Finding>();
    public Channel<Incident> Incidents { get; } =
Channel.CreateUnbounded<Incident>();
    public Channel<DecisionResult> Decisions { get; } =
Channel.CreateUnbounded<DecisionResult>();
    public EventBus()
    {
        // Si le système sature, on jette les plus anciens événements et on
les compte.
        Events = Channel.CreateBounded<SecurityEvent>(
            new BoundedChannelOptions(10_000) { FullMode =
BoundedChannelFullMode.DropOldest },
            _ => Interlocked.Increment(ref _dropped));
    }
    public ValueTask PublishAsync(SecurityEvent e, CancellationToken ct =
default)
        => Events.Writer.WriteAsync(e, ct);
}
```

`RecentEvents` garde les 50 000 derniers événements (dictionnaire concurrent + file pour éliminer les plus anciens). Méthodes: `Add(SecurityEvent)`, `TryGet(Guid, out` `SecurityEvent)`, `GetMany(IEnumerable<Guid>)`. Le corrélateur et l'assistant s'en servent pour retrouver les événements derrière un `Finding`.

## 8.7 Étapes

1. `git checkout develop`, `git pull`, puis `git checkout -b feature/core-contrats`.
2. Dans `JArvIs.Core`, supprimer `Class1.cs`. Créer les dossiers `Models`, `Contracts`, `Bus`, `Paths`.
3. Créer un fichier par type du 4.3 et du 8.4 dans `Models/`, un par interface du 8.5 dans `Contracts/`.
4. Créer `Paths/JArvIsPaths.cs` avec les propriétés du tableau 8.2 et une méthode `EnsureCreated()`.
5. `dotnet build`, commit `feat(core): contrats et modèles`, push, pull request, fusion dans `develop` **avant midi du Jour 1**. Prévenir toute l'équipe.
6. Créer `feature/core-bus-evenements`: `Bus/EventBus.cs`, `Bus/RecentEvents.cs`, `ServiceRegistration.cs` avec `AddJArvIsCore` qui enregistre `EventBus` (singleton, aussi exposé comme `IEventPublisher`) et `RecentEvents` (singleton).
7. Écrire les tests du 8.8, puis pull request.

## 8.8 Tests et critères « Terminé »

- `EventBusTests`: 100 événements publiés, 100 lus dans l'ordre; avec 10 001 événements publiés sans lecteur, `DroppedEvents` vaut 1;
- `RecentEventsTests`: ajout puis récupération par `Id`; au-delà de la capacité, le plus ancien disparaît;
- **Terminé** quand: `dotnet build` et `dotnet test` passent, tous les types du 4.3, 8.4 et 8.5 existent sous les noms exacts de ce document, la branche est fusionnée dans `develop`.

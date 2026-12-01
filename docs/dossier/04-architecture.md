# 4. Architecture

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 4.1 Les six moteurs

| Moteur | Rôle | Projet | Domaines concernés |
| --- | --- | --- | --- |
| Sensor Engine | Collecter les événements du système | JArvIs.Sensors | D02, D03, D06, D07, D04, D05 |
| Detection Engine | Détecter les menaces | JArvIs.Detection | D01, D08, D09 |
| Intelligence Engine | Corréler et interpréter les événements | JArvIs.Intelligence | D11 |
| Decision Engine | Évaluer le risque et décider | JArvIs.Decision | transverse |
| Response Engine | Appliquer les mesures autorisées | JArvIs.Response | D10, D12 |
| Learning Engine | Améliorer les modèles à partir de données fiables | JArvIs.Learning | transverse |

Au-dessus: le **jArvIs Core** (`JArvIs.Core`), bibliothèque commune de contrats et de modèles, et l'interface `JArvIs.UI`.

## 4.2 Le trajet d'un événement

1. Un **capteur** observe quelque chose et publie un `SecurityEvent`.
2. Les **détecteurs** analysent l'événement et publient zéro ou plusieurs `Finding`.
3. L'**Intelligence Engine** regroupe les `Finding` et événements liés dans un `Incident` (c'est la corrélation).
4. Le **Decision Engine** calcule un `RiskScore` de 0 à 100 et propose une `Decision`.
5. Le **Response Engine** exécute les `ResponseAction` autorisées, journalise, et garde de quoi revenir en arrière.
6. L'**Assistant** (D11) produit l'explication lisible, et l'UI l'affiche.

## 4.3 Contrats de données (définitifs)

Ces types sont placés dans `JArvIs.Core/Models`. Aucun autre projet ne les redéfinit.

```text
public enum Severity { Info, Low, Medium, High, Critical }
public sealed record SecurityEvent(
    Guid Id,
    DateTimeOffset Timestamp,
    string Source,        // ex. "D02.Process", "D03.Network"
    string Kind,          // ex. "ProcessStarted", "FileModified",
"ConnectionOpened"
    int? ProcessId,
    string? Path,
    string? Sha256,
    IReadOnlyDictionary<string, string> Data);
public sealed record Finding(
    Guid Id,
    Guid EventId,
    string RuleId,        // ex. "D01-YARA-EICAR", "D06-MASS-MODIFY"
    Severity Severity,
    double Confidence,    // 0.0 à 1.0
    string Summary);
public sealed record Incident(
    Guid Id,
    DateTimeOffset OpenedAt,
    IReadOnlyList<Guid> EventIds,
    IReadOnlyList<Guid> FindingIds,
    string? SubjectPath,
    int? SubjectProcessId);
public enum ActionKind { Observe, AskUser, QuarantineFile, SuspendProcess,
TerminateProcess, BlockConnection, Restore }
public sealed record Decision(
    Guid IncidentId,
    int RiskScore,        // 0 à 100
    IReadOnlyList<ActionKind> Actions,
    bool RequiresUserConfirmation,
    string Reasoning);
```

## 4.4 Autonomie contrôlée (choix retenu)

L'agent agit seul **uniquement** quand deux conditions sont réunies: le score est élevé et l'action est **réversible**.

| Score | Comportement |
| --- | --- |
| 0 à 39 | Observer et journaliser uniquement |
| 40 à 69 | Demander confirmation à l'utilisateur avant toute action |
| 70 à 100 | Agir automatiquement si l'action est réversible (quarantaine, suspension, blocage de connexion). Les actions irréversibles ne sont jamais automatiques |

Règles absolues: jArvIs ne supprime jamais un fichier définitivement sans confirmation; toute action est journalisée avec sa raison; toute quarantaine peut être restaurée; une détection incertaine mène à observer ou à demander, jamais à détruire.

## 4.5 Processus

- `JArvIs.Service` tourne en service Windows avec des droits élevés (nécessaires pour ETW, la quarantaine et le blocage réseau);
- `JArvIs.UI` tourne avec les droits de l'utilisateur et parle au service par tube nommé `jarvis-ipc`.

# 12. Journal et base SQLite: JArvIs.Core/Storage

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier A.** Branche: `feature/core-journal-sqlite`. Livraison: fin du Jour 1 (schéma + journal), dépôts complets au Jour 2.

## 12.1 Choix

Un fichier `jarvis.db` (SQLite) dans `JArvIsPaths.Db`. Paquet: `dotnet add` `src/JArvIs.Core package Microsoft.Data.Sqlite`. Les scripts SQL sont des **ressources embarquées**: dans `JArvIs.Core.csproj`, ajouter `<ItemGroup>` `<EmbeddedResource Include="Storage\Migrations\*.sql" /></ItemGroup>.`

## 12.2 Règles d'accès

- Une connexion par opération (ouvrir, travailler, fermer); jamais de connexion partagée entre threads;
- À chaque ouverture: `PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;`

```text
PRAGMA foreign_keys=ON; ;
```

- Les écritures passent par un `SemaphoreSlim(1,1)` statique dans `Database` (SQLite n'accepte qu'un écrivain à la fois);
- Les dates sont du texte au format ISO 8601 UTC (`DateTimeOffset.ToString("O")`);
- Les GUID sont du texte.

## 12.3 Schéma (migration `001_initial.sql`, définitif)

```text
CREATE TABLE schema_version (version INTEGER NOT NULL);
INSERT INTO schema_version VALUES (1);
CREATE TABLE journal (
  id TEXT PRIMARY KEY, ts TEXT NOT NULL, level TEXT NOT NULL, category TEXT
NOT NULL,
  message TEXT NOT NULL, incident_id TEXT NULL, data_json TEXT NULL);
CREATE INDEX ix_journal_ts ON journal(ts);
CREATE INDEX ix_journal_incident ON journal(incident_id);
CREATE TABLE incidents (
  id TEXT PRIMARY KEY, opened_at TEXT NOT NULL, updated_at TEXT NOT NULL,
closed_at TEXT NULL,
  subject_path TEXT NULL, subject_pid INTEGER NULL, risk_score INTEGER NOT
NULL DEFAULT 0,
  status TEXT NOT NULL, decision_json TEXT NULL);
CREATE TABLE events (
  id TEXT PRIMARY KEY, ts TEXT NOT NULL, source TEXT NOT NULL, kind TEXT NOT
NULL,
  process_id INTEGER NULL, path TEXT NULL, sha256 TEXT NULL, data_json TEXT
NOT NULL);
CREATE TABLE findings (
  id TEXT PRIMARY KEY, incident_id TEXT NULL, event_id TEXT NOT NULL, rule_id
TEXT NOT NULL,
  severity TEXT NOT NULL, confidence REAL NOT NULL, summary TEXT NOT NULL, ts
TEXT NOT NULL);
CREATE TABLE actions (
  id TEXT PRIMARY KEY, incident_id TEXT NOT NULL, kind TEXT NOT NULL, target
TEXT NOT NULL,
  executed_at TEXT NOT NULL, undone_at TEXT NULL, success INTEGER NOT NULL,
  message TEXT NOT NULL, undo_data_json TEXT NULL);
CREATE TABLE quarantine (
  id TEXT PRIMARY KEY, incident_id TEXT NULL, original_path TEXT NOT NULL,
sha256 TEXT NOT NULL,
  stored_path TEXT NOT NULL, quarantined_at TEXT NOT NULL, restored_at TEXT
NULL);
CREATE TABLE pending_confirmations (
  incident_id TEXT PRIMARY KEY, created_at TEXT NOT NULL, status TEXT NOT
NULL);
CREATE TABLE feedback (
  id TEXT PRIMARY KEY, incident_id TEXT NOT NULL, ts TEXT NOT NULL, verdict
TEXT NOT NULL, note TEXT NULL);
CREATE TABLE whitelist (
  sha256 TEXT PRIMARY KEY, added_at TEXT NOT NULL, reason TEXT NOT NULL);
CREATE TABLE hash_cache (
  path TEXT NOT NULL, size INTEGER NOT NULL, mtime_utc TEXT NOT NULL, sha256
TEXT NOT NULL,
  PRIMARY KEY (path, size, mtime_utc));
CREATE TABLE intel_cache (
  kind TEXT NOT NULL, indicator TEXT NOT NULL, verdict TEXT NOT NULL, score
INTEGER NOT NULL,
  fetched_at TEXT NOT NULL, raw_json TEXT NULL, PRIMARY KEY (kind,
indicator));
CREATE TABLE recovery_secrets (
  id INTEGER PRIMARY KEY CHECK (id = 1), pin_hash BLOB NOT NULL, pin_salt
BLOB NOT NULL,
  totp_secret_protected BLOB NOT NULL, enrolled_at TEXT NOT NULL);
CREATE TABLE recovery_codes (
  id INTEGER PRIMARY KEY AUTOINCREMENT, code_hash BLOB NOT NULL, code_salt
BLOB NOT NULL, used_at TEXT NULL);
CREATE TABLE recovery_attempts (
  id INTEGER PRIMARY KEY AUTOINCREMENT, ts TEXT NOT NULL, method TEXT NOT
NULL, success INTEGER NOT NULL);
```

Valeurs autorisées: `incidents.status` = `open`, `pending`, `contained`, `dismissed`, `closed`; `feedback.verdict` = `false_positive`, `confirmed_threat`; `pending_confirmations.status` = `pending`, `approved`, `refused`. Les événements ne sont enregistrés dans `events` que s'ils sont liés à un finding.

## 12.4 Classes à créer dans `Storage/`

| Classe | Rôle et méthodes principales |
| --- | --- |
| Database | Ouvre les connexions avec les PRAGMA, expose le verrou d'écriture |
| Migrator | Lit les scripts NNN_*.sql embarqués, applique ceux dont le numéro dépasse schema_version |
| SqliteJournal | Implémente IJournal (AppendAsync, QueryAsync) |
| IncidentRepository | UpsertAsync(Incident, score, status, decisionJson), AddFindingAsync, AddEventAsync, GetAsync, ListAsync(status?, limit), GetReportAsync(Guid) |
| ActionRepository | AddAsync, GetAsync, MarkUndoneAsync, ListForIncidentAsync |
| QuarantineRepository | AddAsync, GetAsync, ListAsync(includeRestored), MarkRestoredAsync |
| PendingConfirmationRepository | AddAsync, ListPendingAsync, SetStatusAsync |
| FeedbackRepository | AddAsync, ListAsync(since) |
| WhitelistRepository | AddAsync, ContainsAsync(sha256) |
| CacheRepository | GetHashAsync / SetHashAsync; GetIntelAsync / SetIntelAsync |
| MaintenanceRepository | PurgeAsync(olderThan): journal et événements 30 jours, incidents clos 90 jours |

Les dépôts de D12 (`recovery_*`) sont écrits par le Pilier E dans `RecoveryRepository` (chapitre 25), sur le même schéma.

## 12.5 Étapes, tests, « Terminé »

1. Branche `feature/core-journal-sqlite`. Écrire `Database`, `Migrator`, le script `001_initial.sql` du 12.3, puis `SqliteJournal`: **à fusionner avant la fin du Jour 1**.
2. Écrire les dépôts du 12.4 au Jour 2. Chaque dépôt reçoit une interface du même nom précédé de `I` (par exemple `IIncidentRepository`) pour pouvoir être simulé dans les tests.
3. Tests: la migration crée toutes les tables sur une base vide; une deuxième exécution ne fait rien; aller-retour d'un incident avec ses findings; `PurgeAsync` supprime ce qui est trop vieux et garde le reste; 1 000 écritures concurrentes sans erreur « database is locked ».
4. **Terminé** quand les tests passent et que le service journalise réellement dans `jarvis.db` (visible dans DB Browser for SQLite).

Chaque fiche suit le plan du chapitre 1. D10 est traité au chapitre 11 (Pilier A). **Règle des dossiers: un domaine = un dossier = un pilier**, même quand le projet est partagé. Exemple : D01 vit dans `JArvIs.Detection/D01/` (Pilier B), D04 dans `JArvIs.Detection/D04/` (Pilier E). Personne ne modifie le dossier d'un autre pilier: il ouvre une issue `[QUESTION]`.

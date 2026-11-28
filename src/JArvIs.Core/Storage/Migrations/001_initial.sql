CREATE TABLE schema_version (version INTEGER NOT NULL);
INSERT INTO schema_version VALUES (1);

CREATE TABLE journal (
  id TEXT PRIMARY KEY, ts TEXT NOT NULL, level TEXT NOT NULL, category TEXT NOT NULL,
  message TEXT NOT NULL, incident_id TEXT NULL, data_json TEXT NULL);
CREATE INDEX ix_journal_ts ON journal(ts);
CREATE INDEX ix_journal_incident ON journal(incident_id);

CREATE TABLE incidents (
  id TEXT PRIMARY KEY, opened_at TEXT NOT NULL, updated_at TEXT NOT NULL, closed_at TEXT NULL,
  subject_path TEXT NULL, subject_pid INTEGER NULL, risk_score INTEGER NOT NULL DEFAULT 0,
  status TEXT NOT NULL, decision_json TEXT NULL);

CREATE TABLE events (
  id TEXT PRIMARY KEY, ts TEXT NOT NULL, source TEXT NOT NULL, kind TEXT NOT NULL,
  process_id INTEGER NULL, path TEXT NULL, sha256 TEXT NULL, data_json TEXT NOT NULL);

CREATE TABLE findings (
  id TEXT PRIMARY KEY, incident_id TEXT NULL, event_id TEXT NOT NULL, rule_id TEXT NOT NULL,
  severity TEXT NOT NULL, confidence REAL NOT NULL, summary TEXT NOT NULL, ts TEXT NOT NULL);

CREATE TABLE actions (
  id TEXT PRIMARY KEY, incident_id TEXT NOT NULL, kind TEXT NOT NULL, target TEXT NOT NULL,
  executed_at TEXT NOT NULL, undone_at TEXT NULL, success INTEGER NOT NULL,
  message TEXT NOT NULL, undo_data_json TEXT NULL);

CREATE TABLE quarantine (
  id TEXT PRIMARY KEY, incident_id TEXT NULL, original_path TEXT NOT NULL, sha256 TEXT NOT NULL,
  stored_path TEXT NOT NULL, quarantined_at TEXT NOT NULL, restored_at TEXT NULL);

CREATE TABLE pending_confirmations (
  incident_id TEXT PRIMARY KEY, created_at TEXT NOT NULL, status TEXT NOT NULL);

CREATE TABLE feedback (
  id TEXT PRIMARY KEY, incident_id TEXT NOT NULL, ts TEXT NOT NULL, verdict TEXT NOT NULL, note TEXT NULL);

CREATE TABLE whitelist (
  sha256 TEXT PRIMARY KEY, added_at TEXT NOT NULL, reason TEXT NOT NULL);

CREATE TABLE hash_cache (
  path TEXT NOT NULL, size INTEGER NOT NULL, mtime_utc TEXT NOT NULL, sha256 TEXT NOT NULL,
  PRIMARY KEY (path, size, mtime_utc));

CREATE TABLE intel_cache (
  kind TEXT NOT NULL, indicator TEXT NOT NULL, verdict TEXT NOT NULL, score INTEGER NOT NULL,
  fetched_at TEXT NOT NULL, raw_json TEXT NULL, PRIMARY KEY (kind, indicator));

CREATE TABLE recovery_secrets (
  id INTEGER PRIMARY KEY CHECK (id = 1), pin_hash BLOB NOT NULL, pin_salt BLOB NOT NULL,
  totp_secret_protected BLOB NOT NULL, enrolled_at TEXT NOT NULL);
CREATE TABLE recovery_codes (
  id INTEGER PRIMARY KEY AUTOINCREMENT, code_hash BLOB NOT NULL, code_salt BLOB NOT NULL, used_at TEXT NULL);
CREATE TABLE recovery_attempts (
  id INTEGER PRIMARY KEY AUTOINCREMENT, ts TEXT NOT NULL, method TEXT NOT NULL, success INTEGER NOT NULL);
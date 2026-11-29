CREATE TABLE advice_log (
  id TEXT PRIMARY KEY, advice_id TEXT NOT NULL, shown_at TEXT NOT NULL,
  status TEXT NOT NULL, responded_at TEXT NULL);
CREATE INDEX ix_advice_log_advice ON advice_log(advice_id, shown_at);
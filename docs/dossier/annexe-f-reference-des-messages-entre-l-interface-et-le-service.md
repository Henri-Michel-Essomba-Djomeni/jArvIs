# Annexe F: Référence des messages entre l'interface et le service

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

Enveloppe (9.4): `{ "type": "...", "id": "<guid>", "payload": {... } }`, noms en camelCase. Une erreur répond `{ "error": "<code>" }`. `FindingDto` = `{ ruleId,` `severity, confidence, summary }`. `verdict` vaut `Rien d'anormal`, `Suspect` ou Dangereux (règle du 18.2).

| Type | Admin | Charge | Réponse | Gestionnaire |
| --- | --- | --- | --- | --- |
| GetStatus | non | aucune | { version, startedAt, eventsProcessed, droppedEvents } | A, CoreIpcHandler |
| GetIncidents | non | { status?, limit? } | liste de { id, openedAt, updatedAt, status, riskScore, subjectPath, subjectPid } | A |
| GetIncidentReport | non | { incidentId } | IncidentReport | A |
| GetJournal | non | { since?, category?, incidentId?, limit? } | liste de JournalEntry | A |
| GetQuarantine | non | { includeRestored? } | liste de { id, originalPath, sha256, quarantinedAt, restoredAt } | A |
| GetModules | non | aucune | liste de { code, enabled } | A |
| RunAudit | non | aucune | AuditReport (22.2) | B, D08/AuditIpcHandler |
| ScanPath | non | { path } | { sha256, verdict, findings[] } | B, D01/ScanIpcHandler.cs (à ajouter à la liste du 15.3: appelle FileScanDetector.AnalyzeAsync avec un ScanRequested non publié) |
| AnalyzeEmail | non | { path } | { verdict, findings[] } | E, D04/EmailIpcHandler |
| CheckUrl | non | { url, origin } | { verdict, findings[] } | E, D05/UrlIpcHandler |
| AskAssistant | non | { question, incidentId? } | { answer, onlineAvailable } | D, AssistantIpcHandler |
| UserDecision | oui | { incidentId, approved, terminateProcess? } | liste d' ActionResult | A (si terminateProcess et approved sont vrais: TerminateProcess avec ConfirmedByUser = true sur SubjectProcessId) |
| RestoreQuarantine | oui | { id } | ActionResult | A |
| SetModule | oui | { code, enabled } | { ok } | A |
| SetAutonomy | oui | { observeBelow, autoActFrom, allowAutoActions } | { ok } | A |
| RecoveryEnroll | oui | 25.3 | 25.3 | E, D12/RecoveryIpcHandler |
| RecoveryVerify | oui | 25.4 | 25.4 | E, D12/RecoveryIpcHandler |
| InjectEvent | oui (Debug seulement) | un SecurityEvent JSON | { ok } | A, Debug/DebugIpcHandler |

Notifications du service vers l'interface (sans `id`): `IncidentOpened` et `IncidentUpdated` (`{ incidentId, riskScore, status }`), `ActionExecuted` ({ `incidentId, action }` avec un `ActionResult`), `ConfirmationRequired` ({ `incidentId, riskScore, reasoning, proposedActions[] }), StatusChanged ({ state` } avec `Protégé`, `Attention` ou `Menace`).

Fin du dossier.

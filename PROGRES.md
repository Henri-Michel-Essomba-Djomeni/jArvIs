# PROGRES.md : Pilier A (Essomba)

Dernière mise à jour : 02/12/2026. Source de vérité du travail ; `jArvIs_suivi_projet.xlsx` reste le suivi de l'équipe.

## Terminé (dans develop)
- T01 solution et projets · T02 contrats du Core · T03 EventBus et RecentEvents · T04 journal SQLite et migrations
- Dépôts du Core (`feature/core-depots`) : incidents, actions, confirmations, feedback, quarantaine, liste blanche,
  cache de hash, purge à 30 et 90 jours
- T41 migration `002_advice.sql` et `AdviceLogRepository` (débloque T38 de Valdez)
- T05 service Windows, workers, tube nommé · T06 moteur de décision et `DecisionWorker`
- T07 quarantaine AES-GCM · T08 blocage réseau (`netsh`) et expiration à 24 h
- T09 suspension, reprise, arrêt de processus (`feature/d10-reponse-retour-arriere`, contenu intégré)
- **T10 `feature/service-debug-injection` (PR #46, fusionnée)** : `IpcBroadcaster`, `IpcException`, `IpcPayload`,
  `CoreMessages`, `ModuleSwitch`, `AutonomyConfigProvider.Save`, handlers IPC (`Incident`, `Quarantine`, `Config`,
  `Debug`, `Response`), `ResponseOrchestrator` (11.7), `UserDecision`, notifications
  `IncidentOpened`/`IncidentUpdated`/`ActionExecuted`/`ConfirmationRequired`/`StatusChanged`, preuves
  `Logs\evidence\<incidentId>.json` (rapport + SHA-256). `CorrelationWorker` (13.5, commit `6044e1f`) branché sur
  `ICorrelator` : nouvel incident persisté seulement si absent, `AddEventAsync`, `AddFindingAsync`, publication dans
  `EventBus.Incidents`. Validé : 107 tests Service+Response verts ; suite complète verte.
- **T40 `feature/decision-ajustement-modele` (PR #47, fusionnée)** : `DecisionEngine` applique `IScoreAdjuster` après
  `RiskScorer` (`clamp(score + ajustement, 0, 100)`, ajustement borné à ±15), plancher 70 si finding `Critical` confiance >= 0.9
  (sauf `ForcedZero`), raisonnement inclut `ajustement du modèle: ±N`. Validé : 73 tests Decision verts ; suite complète 921 verts.
- **Intégration globale develop** : PR #35 à #48 fusionnées. D01 à D12, UI (shell, tableau de bord, incidents, quarantaine,
  outils, audit, paramètres, apprentissage), Learning (dataset, modèle, collecte), Intelligence (corrélation, explications, conseils),
  Tools (EventInjector, RansomSim, UnknownApp, ModelTrainer) intégrés dans `develop`.

## À faire, dans l'ordre
1. **T11 `feature/tests-scenarios-demo` (Jour 6)** : rejouer S1 à S10 en VM deux fois de suite, avec priorité A sur
   S1, S2, S3, S4 et **S10** (faux positif, mode Assistance). Vérifier aussi les critères **S12** (apprentissage : 3 refus,
   réentraînement, score plus bas mesuré, historique, plancher 70). Produire script/checklist reproductible.
2. **Checklist Annexe C / remise** : build 0 avertissement, tests verts, noms conformes, aucun secret/binaire, branche à jour,
   installeur .exe (Setup) prêt pour le professeur.

## Dossier (Essomba, responsable)
- `docs/dossier/` : dossier Markdown (v1.0 + v1.1), script `docs/outils/pdf_vers_markdown.py`, PDF non versionnés.
- À vérifier avant remise : tableau 6.3 (branches annexe E v1.1), annexe D (Response réf. Decision, handlers IPC, cache réputation, T41).

## Dépendances (état `origin/develop` au 02/12/2026)
- Fusionnées : D01 à D12, UI, Learning, Intelligence, Tools, T09, T10 (PR #46), T40 (PR #47), T27, T29/T41 et dépendances associées.
- Non fusionnée (ancienne, contenu déjà intégré) : `feature/d10-reponse-retour-arriere`.
- Blocage A : **aucun blocage code** ; T11 dépend de validation VM/end-to-end.

## Manuel (VM, terminal administrateur)
- Suspendre/reprendre programme compteur · règle pare-feu (`wf.msc`) ·
  `dotnet run --project tools/EventInjector -- connection --pid 4242 --remote 203.0.113.50 --port 4444`
- Après quarantaine réelle : `%ProgramData%\jArvIs\logs\evidence\<incidentId>.json` (`reportSha256`, `fileSha256`).
- UI : vérifier `ConfirmationRequired`, approuver/refuser, `StatusChanged` (Protégé/Attention/Menace), S10 en mode Assistance.
- S12 : 3 refus faux positif, réentraînement, score plus bas mesuré, `risk.metrics.json`, `metrics.history.jsonl`.

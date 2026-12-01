# PROGRES.md : Pilier A (Essomba)

Dernière mise à jour : 01/12/2026. Source de vérité du travail ; `jArvIs_suivi_projet.xlsx` reste le suivi de l'équipe.

## Terminé (dans develop, sauf mention)
- T01 solution et projets · T02 contrats du Core · T03 EventBus et RecentEvents · T04 journal SQLite et migrations
- Dépôts du Core (`feature/core-depots`) : incidents, actions, confirmations, feedback, quarantaine, liste blanche,
  cache de hash, purge à 30 et 90 jours
- T41 migration `002_advice.sql` et `AdviceLogRepository` (débloque T38 de Valdez)
- T05 service Windows, workers, tube nommé · T06 moteur de décision et `DecisionWorker`
- T07 quarantaine AES-GCM · T08 blocage réseau (`netsh`) et expiration à 24 h
- T09 suspension, reprise, arrêt de processus : poussée et fusionnée dans `develop` (`feature/d10-reponse-retour-arriere`)

## T10 `feature/service-debug-injection` (terminé, pas encore fusionné)
**Partie 1** (commit `6f73f4d`) : `IpcBroadcaster`, `IpcException`, `IpcPayload`, `CoreMessages`, `ModuleSwitch.GetAll/SetEnabled`,
`AutonomyConfigProvider.Save`, `IncidentIpcHandler`, `QuarantineIpcHandler`, `ConfigIpcHandler`, `DebugIpcHandler`
(Debug seulement), notifications du tube. Validé par 66 tests IPC et la suite complète.
**Partie 2** (commit `3e83cc4`) : `ResponseOrchestrator` (11.7), `ResponseIpcHandler` (`UserDecision`), notifications
`IncidentOpened`/`IncidentUpdated`/`ActionExecuted`/`ConfirmationRequired`/`StatusChanged`, preuves
`Logs\evidence\<incidentId>.json` (rapport complet + SHA-256 du document et des fichiers), cibles fichier,
processus (`pid:<n>;start:<date>`, via `SystemProcessStartTimeProvider`) et IP (`RecentEvents`, `ConnectionOpened`).
`UserDecision` approuvée : mêmes actions avec `ConfirmedByUser=true`, plus `TerminateProcess` si demandé ; refusée :
confirmation `refused`, incident `dismissed` (faux positif), feedback `false_positive`.
**Règle `StatusChanged` validée par Essomba** : Protégé = aucun incident actif ; Menace = au moins un score ≥ 70 ;
sinon Attention (score < 70 ou confirmation en attente) ; notification seulement quand l'état change.
**Validé le 01/12/2026** : 107 tests Service+Response verts en 25 s ; build solution 0 avertissement ; suite complète
verte (664 réussis, 1 ignoré attendu, 2 min 04). Correctifs confirmés : tampons 65536 dans `IpcServer.CreatePipe`,
délai d'envoi dans `IpcBroadcaster`, `Timeout` sur les tests IPC.

## En cours / fait récemment
- **CorrelationWorker (13.5) branché** (commit `6044e1f`) : `RecentEvents.TryGet`, `ICorrelator.Correlate`, nouvel incident
  persisté (`UpsertAsync`, score 0, open) seulement s'il n'existe pas, `AddEventAsync`, `AddFindingAsync` (incidentId null si
  pas d'incident), puis publication dans `EventBus.Incidents`. Tests avec faux corrélateur verts (4 tests).

## À faire, dans l'ordre
1. T40 `feature/decision-ajustement-modele` (14.5) : ajustement de -15 à +15, plancher 70 si un finding Critical de
   confiance 0,9 ou plus. **Dépendance T29 présente dans `origin/develop`** (`IScoreAdjuster`, `MlScoreAdjuster`,
   `NullScoreAdjuster`, tests) : non bloqué côté contrat.
2. T11 `feature/tests-scenarios-demo` (Jour 6) : scénarios S1 à S10, dont S10 (faux positif, mode Assistance) pour A.
   Dépend de toutes les branches.

## Dossier (Essomba, responsable)
`docs/dossier/` contient le dossier converti en Markdown (un fichier par chapitre, `v1.1/` pour la mise à jour) ;
script `docs/outils/pdf_vers_markdown.py`, PDF non versionnés (`.gitignore`).
À ajouter au tableau 6.3 : `feature/core-depots`, `feature/core-migration-advice`, et les cinq branches de l'annexe E v1.1.
À ajouter à l'annexe D : Response référence Decision ; `CoreIpcHandler` réparti en plusieurs fichiers
(dont `ResponseIpcHandler`) ; `CacheRepository` sans cache de réputation (géré par `SqliteIntelCache`, D09) ;
ligne T41 au suivi.

## Dépendances (état de `origin/develop` au 01/12/2026, après `git fetch`)
`origin/develop` : `8439639` (fetch du 01/12/2026, PR #35 T27 fusionnée).
Fusionnées/utiles dans develop : `feature/d10-reponse-retour-arriere` (T09), `feature/d11-conseils-ami`, toutes les branches D01 à D03,
D06 à D09, `feature/service-hote-windows`, `feature/decision-score-risque`, `feature/tools-*`, `feature/intel-correlation` (T27),
et contrats/impl T29 (`IScoreAdjuster`, `MlScoreAdjuster`, `NullScoreAdjuster` présents dans develop).
**Non fusionnées** (branches distantes non mergées dans `origin/develop`) : `feature/learning-modele-score` (branche non mergée,
mais artefacts T29 présents dans develop), `feature/d05-protection-web`, `feature/ui-shell-wpf`, `feature/ui-tableau-bord`,
`feature/tools-modeltrainer`, `feature/d12-recuperation-compte`, `feature/service-debug-injection` (courante).

## Manuel (VM, terminal administrateur)
Suspendre puis reprendre un programme compteur · créer puis retirer une règle pare-feu (`wf.msc`) ·
`dotnet run --project tools/EventInjector -- connection --pid 4242 --remote 203.0.113.50 --port 4444` ·
après une quarantaine réelle, ouvrir `%ProgramData%\jArvIs\logs\evidence\<incidentId>.json` (rapport complet,
`reportSha256`, `fileSha256`) · quand l'UI sera fusionnée, vérifier `ConfirmationRequired`, approuver/refuser et
`StatusChanged` (Protégé/Attention/Menace).
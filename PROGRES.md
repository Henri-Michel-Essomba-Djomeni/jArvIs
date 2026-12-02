PROGRES.md : Pilier A (Essomba)

Dernière mise à jour : 01/12/2026. Source de vérité du travail ; jArvIs_suivi_projet.xlsx reste le suivi de l'équipe.

Terminé (dans develop, sauf mention)

T01 solution et projets · T02 contrats du Core · T03 EventBus et RecentEvents · T04 journal SQLite et migrations

Dépôts du Core (feature/core-depots) : incidents, actions, confirmations, feedback, quarantaine, liste blanche,
cache de hash, purge à 30 et 90 jours

T41 migration 002_advice.sql et AdviceLogRepository (débloque T38 de Valdez)

T05 service Windows, workers, tube nommé · T06 moteur de décision et DecisionWorker

T07 quarantaine AES-GCM · T08 blocage réseau (netsh) et expiration à 24 h

T09 suspension, reprise, arrêt de processus : poussée et fusionnée dans develop (feature/d10-reponse-retour-arriere)

T10 feature/service-debug-injection (terminé, pas encore fusionné)

Partie 1 (commit 6f73f4d) : IpcBroadcaster, IpcException, IpcPayload, CoreMessages, ModuleSwitch.GetAll/SetEnabled,
AutonomyConfigProvider.Save, IncidentIpcHandler, QuarantineIpcHandler, ConfigIpcHandler, DebugIpcHandler
(Debug seulement), notifications du tube. Validé par 66 tests IPC et la suite complète.
Partie 2 (commit 3e83cc4) : ResponseOrchestrator (11.7), ResponseIpcHandler (UserDecision), notifications
IncidentOpened/IncidentUpdated/ActionExecuted/ConfirmationRequired/StatusChanged, preuves
Logs\evidence\<incidentId>.json (rapport complet + SHA-256 du document et des fichiers), cibles fichier,
processus (pid:<n>;start:<date>, via SystemProcessStartTimeProvider) et IP (RecentEvents, ConnectionOpened).

UserDecision { incidentId, approved, terminateProcess? } (administrateur) : approuvé, mêmes actions avec
ConfirmedByUser=true (et TerminateProcess si terminateProcess) + ligne confirmed_threat dans feedback ;
refusé, statut refused, incident dismissed, ligne false_positive (dossier 11.7 et 14.6). Réponse : liste d'ActionResult.
Règle StatusChanged validée par Essomba : Protégé = aucun incident actif ; Menace = au moins un score ≥ 70 ;
sinon Attention (score < 70 ou confirmation en attente) ; notification seulement quand l'état change.
Validé le 01/12/2026 : 107 tests Service+Response verts en 25 s ; build solution 0 avertissement ; suite complète
verte (664 réussis, 1 ignoré attendu, 2 min 04). Correctifs confirmés : tampons 65536 dans IpcServer.CreatePipe,
délai d'envoi dans IpcBroadcaster, Timeout sur les tests IPC.

En cours / fait récemment

CorrelationWorker (13.5) branché (commit 6044e1f) : RecentEvents.TryGet, ICorrelator.Correlate, nouvel incident
persisté (UpsertAsync, score 0, open) seulement s'il n'existe pas, AddEventAsync, AddFindingAsync (incidentId null si
pas d'incident), puis publication dans EventBus.Incidents. Tests avec faux corrélateur verts (4 tests).

À faire, dans l'ordre

Fusionner la PR T10 (feature/service-debug-injection, Essomba) : verte, CorrelationWorker inclus
(commit 6044e1f). T27 feature/intel-correlation est fusionnée dans develop.

T11 feature/tests-scenarios-demo (Jour 6) : scénarios S1 à S10, dont S10 (faux positif, mode Assistance) pour A.
Dépend de toutes les branches.

T40 feature/decision-ajustement-modele (terminé, pas encore fusionné)

Commit 68c73c5 : DecisionEngine applique IScoreAdjuster après le score du RiskScorer (clamp(score + ajustement, 0, 100),
ajustement borné à ±15), plancher 70 si un finding Critical a une confiance >= 0.9 (sauf ForcedZero), et ajoute
ajustement du modèle: ±N dans le raisonnement. Dépendance T29 présente dans origin/develop.

Validé le 01/12/2026 : dotnet build JArvIs.sln 0 avertissement ; dotnet test --filter "FullyQualifiedName~Decision" (73 verts) ;
suite complète dotnet test JArvIs.sln --blame-hang-timeout 15m --blame-hang-dump-type none (921 verts, 0 échec).

Dossier (Essomba, responsable)

docs/dossier/ contient le dossier converti en Markdown (un fichier par chapitre, v1.1/ pour la mise à jour) ;
script docs/outils/pdf_vers_markdown.py, PDF non versionnés (.gitignore).
À ajouter au tableau 6.3 : feature/core-depots, feature/core-migration-advice, et les cinq branches de l'annexe E v1.1.
À ajouter à l'annexe D : Response référence Decision ; CoreIpcHandler réparti en plusieurs fichiers
(dont ResponseIpcHandler) ; CacheRepository sans cache de réputation (géré par SqliteIntelCache, D09) ;
ligne T41 au suivi.

Dépendances (état de origin/develop au 01/12/2026, après git fetch)

origin/develop : 8439639 (fetch du 01/12/2026, PR #35 T27 fusionnée).
Fusionnées/utiles dans develop : feature/d10-reponse-retour-arriere (T09), feature/d11-conseils-ami, toutes les branches D01 à D03,
D06 à D09, feature/service-hote-windows, feature/decision-score-risque, feature/tools-*, feature/intel-correlation (T27),
et contrats/impl T29 (IScoreAdjuster, MlScoreAdjuster, NullScoreAdjuster présents dans develop).
Non fusionnées (branches distantes non mergées dans origin/develop) : feature/learning-modele-score (T29, artefacts présents dans develop),
feature/d04-analyse-email, feature/d05-protection-web, feature/ui-shell-wpf, feature/ui-tableau-bord,
feature/tools-modeltrainer, feature/d12-recuperation-compte, feature/service-debug-injection, feature/decision-ajustement-modele.

Manuel (VM, terminal administrateur)

Suspendre puis reprendre un programme compteur · créer puis retirer une règle pare-feu (wf.msc) ·
dotnet run --project tools/EventInjector -- connection --pid 4242 --remote 203.0.113.50 --port 4444 ·
après une quarantaine réelle, ouvrir %ProgramData%\jArvIs\logs\evidence\<incidentId>.json (rapport complet,
reportSha256, fileSha256) · quand l'UI sera fusionnée, vérifier ConfirmationRequired, approuver/refuser et
StatusChanged (Protégé/Attention/Menace).
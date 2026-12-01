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

## En cours : T10 `feature/service-debug-injection`
Partie 1 terminée : `IpcBroadcaster`, `IpcException`, `IpcPayload`, `CoreMessages`, `ModuleSwitch.GetAll/SetEnabled`,
`AutonomyConfigProvider.Save`, `IncidentIpcHandler`, `QuarantineIpcHandler`, `ConfigIpcHandler`, `DebugIpcHandler`
(Debug seulement), notifications du tube. Commit `6f73f4d`.
**Validé le 01/12/2026** : 66 tests IPC verts en 20 s ; suite complète verte (655 réussis, 1 ignoré attendu, 3 min 24).
Correctifs confirmés : tampons 65536 dans `IpcServer.CreatePipe`, délai d'envoi dans `IpcBroadcaster`, `Timeout` sur les tests IPC.

## À faire, dans l'ordre
1. **T10 partie 2** (aucune dépendance) : orchestrateur de réponse du 11.7, `ResponseWorker`, message `UserDecision`,
   notifications. Règles (dossier 11.7 et annexe F) :
   - Pour chaque `DecisionResult` dont les actions ne sont pas seulement Observe : si confirmation requise, insérer
     dans `pending_confirmations` (pending) et notifier `ConfirmationRequired { incidentId, riskScore, reasoning, proposedActions[] }` ;
     sinon exécuter via `IResponder`, dans l'ordre SuspendProcess, BlockConnection, QuarantineFile, puis notifier
     `ActionExecuted { incidentId, action }`.
   - Cibles : fichier = `Incident.SubjectPath` ; processus = `ProcessTarget.Format(pid, date de démarrage du processus)` ;
     IP = adresses publiques distinctes des événements `ConnectionOpened` de l'incident dont `ProcessId` correspond
     (`RecentEvents`, `Data["RemoteAddress"]`).
   - Preuves : `Logs\evidence\<incidentId>.json` avec l'`IncidentReport` complet et les SHA-256.
   - `UserDecision { incidentId, approved, terminateProcess? }` (administrateur) : approuvé, mêmes actions avec
     `ConfirmedByUser=true` (et TerminateProcess si `terminateProcess`) ; refusé, statut refused et ligne `false_positive`
     dans `feedback`. Réponse : liste d'`ActionResult`.
   - Notifications `IncidentOpened` et `IncidentUpdated { incidentId, riskScore, status }` ; `StatusChanged { state }`
     avec Protégé, Attention ou Menace (règle de calcul **à proposer à Essomba**, le dossier ne la fixe pas).
3. `CorrelationWorker` (13.5). **Dépend de T27 `feature/intel-correlation` (Raïssa)** : corrélateur optionnel, test avec faux.
   Le test D08 `CorrelationTests` est ignoré tant que le corrélateur manque.
4. T40 `feature/decision-ajustement-modele` (14.5) : ajustement de -15 à +15, plancher 70 si un finding Critical de
   confiance 0,9 ou plus. **Dépend de T29 (Raïssa)** pour `JArvIs.Core/Contracts/IScoreAdjuster.cs` : s'il manque, s'arrêter.
5. T11 `feature/tests-scenarios-demo` (Jour 6) : scénarios S1 à S10, dont S10 (faux positif, mode Assistance) pour A.
   Dépend de toutes les branches.

## Dossier (Essomba, responsable)
`docs/dossier/` contient le dossier converti en Markdown (un fichier par chapitre, `v1.1/` pour la mise à jour) ;
script `docs/outils/pdf_vers_markdown.py`, PDF non versionnés (`.gitignore`).
À ajouter au tableau 6.3 : `feature/core-depots`, `feature/core-migration-advice`, et les cinq branches de l'annexe E v1.1.
À ajouter à l'annexe D : Response référence Decision ; `CoreIpcHandler` réparti en quatre fichiers ; `CacheRepository`
sans cache de réputation (géré par `SqliteIntelCache`, D09) ; ligne T41 au suivi.

## Dépendances (état de `origin/develop` au 01/12/2026)
Fusionnées : `feature/d10-reponse-retour-arriere` (T09), `feature/d11-conseils-ami`, toutes les branches D01 à D03,
D06 à D09, `feature/service-hote-windows`, `feature/decision-score-risque`, `feature/tools-*`.
**Non fusionnées** : `feature/intel-correlation` (T27, bloque l'étape 3), `feature/learning-modele-score` (T29, bloque T40),
`feature/d04-analyse-email`, `feature/d05-protection-web`, `feature/ui-shell-wpf`, `feature/ui-tableau-bord`,
`feature/tools-modeltrainer`, `feature/d12-recuperation-compte`, `feature/service-debug-injection` (courante).

## Manuel (VM, terminal administrateur)
Suspendre puis reprendre un programme compteur · créer puis retirer une règle pare-feu (`wf.msc`) ·
`dotnet run --project tools/EventInjector -- connection --pid 4242 --remote 203.0.113.50 --port 4444`.
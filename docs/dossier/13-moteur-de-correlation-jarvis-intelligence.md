# 13. Moteur de corrélation: JArvIs.Intelligence

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

> Partie 3: Les 12 domaines

**Pilier D.** Branche: `feature/intel-correlation`. Livraison: Jour 2.

## 13.1 Vocabulaire des événements (définitif)

Tous les capteurs et détecteurs parlent ce vocabulaire. Les valeurs de `Data` sont des chaînes; les dates sont en ISO 8601 UTC (`"O"`); les clés sont sensibles à la casse.

| Kind | Source | Champs et clés Data | Producteur |
| --- | --- | --- | --- |
| ProcessStarted | D02.Process | ProcessId, Path (image); ParentProcessId, CommandLine (500 caractères max), StartTimeUtc, IsSystem (true ou false) | D02 |
| ProcessExited | D02.Process | ProcessId | D02 |
| FileCreated, FileModified, FileRenamed, FileDeleted | D02.File | Path; OldPath (renommage), Extension | D02 |
| FileDownloaded | D02.File | Path; ZoneId, HostUrl, ReferrerUrl (si présents) | D02 |
| RegistryValueSet | D02.Registry | Path (exécutable visé, si identifiable); Key, ValueName, OldValue, NewValue | D02 |
| ConnectionOpened | D03.Network | ProcessId; LocalAddress, LocalPort, RemoteAddress, RemotePort, ImagePath | D03 |
| PortListening | D03.Network | ProcessId; LocalAddress, LocalPort, ImagePath | D03 |
| MassFileActivity | D06.Ransomware | ProcessId (si attribué); FileCount, WindowSeconds, DistinctFolders, EntropyRatio, NewExtension | D06 |
| DeviceArrived | D07.Device | Root, DriveLetter, VolumeLabel, SerialNumber, FileSystem | D07 |
| ScanRequested | D01.Scan | Path | D07, interface |
| EmailDropped | D04.Email | Path (fichier.eml) | D04 |
| UrlObserved | D05.Web | Url, Origin (clipboard, download, email ou user) | D05 |
| AuditRequested | D08.Audit | aucune | Service, interface |

## 13.2 Fichiers

```text
JArvIs.Intelligence/
├─ Correlation/Correlator.cs          implémente ICorrelator
├─ Correlation/ProcessTree.cs         arbre des processus
├─ Correlation/ProcessTreeFeeder.cs   IDetector (ModuleCode "INTEL") qui
alimente l'arbre
├─ Explanation/                       chapitre 24
└─ ServiceRegistration.cs
```

`ProcessTreeFeeder` gère `ProcessStarted` et `ProcessExited`, met à jour l'arbre et renvoie toujours une liste vide de findings. Le corrélateur et le feeder partagent la même instance de `ProcessTree` (singleton).

## 13.3 Algorithme de `Correlate` (définitif)

1. Si `triggeringEvent` est `null` (événement sorti du cache), journaliser un avertissement et retourner `null`.
2. **Module du finding** = préfixe de `RuleId` avant le premier tiret (`D01` dans `D01-YARA-EICAR`).
3. **Chercher un incident existant** parmi ceux mis à jour depuis moins de 10 minutes (état en mémoire du corrélateur). Un incident correspond si une seule de ces conditions est vraie: même `SubjectProcessId`; le processus de l'événement est un descendant de `SubjectProcessId` (`ProcessTree.IsDescendant`); même `SubjectPath` (chemins comparés après `Path.GetFullPath` et mise en minuscules); même `Sha256` que l'un des événements de l'incident; le `Path` de l'événement est l'exécutable d'un processus de l'incident (cas d'une clé de registre `Run` qui pointe vers le programme suspect).
4. **Trouvé**: ajouter `EventId` et `FindingId` (copie du record avec `with`), compléter `SubjectPath` et `SubjectProcessId` s'ils étaient `null`, retourner l'incident mis à jour.
5. **Pas trouvé**: si la gravité du finding est `Info` **ou** si son module est `D08`, retourner `null`: un finding de confiance ou un audit n'ouvre jamais un incident à lui seul. Sinon créer l'incident (`Id = Guid.NewGuid()`, `OpenedAt = DateTimeOffset.UtcNow`, `SubjectPath` et `SubjectProcessId` pris sur l'événement) et le retourner.
6. Les mises à jour sont **toujours** retournées, même sans nouveauté: c'est le moteur de décision (cooldown, 10.6) qui évite de répéter les actions, et l'interface qui limite son rafraîchissement. Le corrélateur ne fusionne pas deux incidents déjà ouverts (limite V1, à annoncer en soutenance).

## 13.4 Arbre des processus

```text
Dictionary<int, ProcessNode> ; ProcessNode(Pid, ParentPid, StartTimeUtc,
```

- `Path)`, alimenté par `ProcessStarted` (`Data["ParentProcessId"]`, `Data["StartTimeUtc"]`).
- `IsDescendant(pid, ancestorPid)` remonte les parents, 32 niveaux au maximum.
- **Garde anti-réutilisation de PID**: un parent n'est accepté que si sa date de démarrage est antérieure à celle de son enfant; sinon on s'arrête (parent inconnu).
- Les nœuds d'un processus terminé sont gardés 10 minutes (la corrélation arrive souvent après la fin du processus). Plafond: 20 000 nœuds, les plus anciens sont supprimés.

## 13.5 Obligations envers le Pilier A

Ces deux points sont à réaliser dans `JArvIs.Service` (chapitre 9):

1. **`CorrelationWorker`**, pour chaque `Finding` lu: retrouver l'événement (`RecentEvents.TryGet`), appeler `Correlate`, puis, dans cet ordre: si l'incident est nouveau, `UpsertAsync(incident, 0, "open", null)`; `AddEventAsync` de l'événement; `AddFindingAsync` (avec `incident_id` vide si `Correlate` a renvoyé `null`, par exemple pour D08); enfin écrire l'incident dans `EventBus.Incidents` s'il n'est pas `null`.
2. **`IModuleSwitch.IsEnabled`** doit renvoyer `true` pour un code absent de `modules.json` (c'est le cas de `"INTEL"`).

## 13.6 Tests et « Terminé »

- Trois findings sur le même processus donnent un seul incident;
- un finding sur un processus enfant rejoint l'incident du parent;
- un finding `Info` ou `D08` seul retourne `null`; un `Info` arrivant après un incident ouvert s'y rattache;
- même chemin depuis deux événements différents: un seul incident; chemins et processus différents: deux incidents;
- 11 minutes plus tard, un finding sur le même processus ouvre un nouvel incident;
- réutilisation de PID: un « parent » plus récent que son enfant n'est pas un ancêtre;
- **Terminé** quand le scénario S2 du chapitre 29 produit **un seul incident** réunissant des findings de D01, D02 et D09.

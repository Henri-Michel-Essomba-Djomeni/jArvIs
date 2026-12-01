# 16. D02 Surveillance comportementale: JArvIs.Sensors/D02

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier C.** Branches: `feature/d02-capteur-processus` (Jour 2), `feature/d02-capteur-fichiers` (Jour 3), `feature/d02-capteur-registre` (Jour 3). Au Jour 1, le Pilier C lève le risque R2 (ETW).

## 16.1 Objectif

Observer en continu ce que font les programmes (démarrages, fichiers, registre) et le publier sous forme d'événements (13.1). Les détecteurs de D02 transforment les situations anormales en findings.

## 16.2 Piège majeur: le service tourne en SYSTEM

Le service ne s'exécute pas sous le compte de l'utilisateur. Conséquences, à respecter partout:

```text
Environment.GetFolderPath(SpecialFolder.UserProfile) et
```

- `Registry.CurrentUser` renvoient ceux du compte SYSTEM, **pas** ceux de l'utilisateur;
- les dossiers à surveiller se trouvent en énumérant `C:\Users\*` (en excluant `Public`, `Default`, `Default User`, `All Users`);
- le registre des utilisateurs se lit sous `Registry.Users`, une sous-clé par SID: ignorer les SID `S-1-5-18`, `S-1-5-19`, `S-1-5-20`, `.DEFAULT` et les clés se terminant par `_Classes`.

## 16.3 Fichiers

```text
JArvIs.Sensors/D02/
├─ Process/IProcessSource.cs
├─ Process/EtwProcessSource.cs      source principale
├─ Process/WmiProcessSource.cs      repli (R2)
├─ Process/ProcessSensor.cs         ISensor, choisit la source
├─ Files/FileSensor.cs              ISensor
├─ Files/MotwReader.cs              (copie locale, 10 lignes)
├─ Registry/RegistrySensor.cs       ISensor
├─ BehaviorDetector.cs              IDetector (ModuleCode "D02")
└─ ServiceRegistration.cs           (partagé avec D03, D06, D07)
```

## 16.4 Capteur de processus

```text
public sealed record ProcessInfo(int ProcessId, int ParentProcessId, string?
ImagePath,
    string? CommandLine, DateTimeOffset StartTimeUtc);
public interface IProcessSource
{
    event Action<ProcessInfo> ProcessStarted;
    void Start();
    void Stop();
}
```

**Source principale (ETW)**: paquet `dotnet add src/JArvIs.Sensors package` `Microsoft.Diagnostics.Tracing.TraceEvent`. Squelette (les noms exacts des propriétés se confirment à la compilation):

```text
using var session = new TraceEventSession("JArvIsKernelSession");
session.EnableKernelProvider(KernelTraceEventParser.Keywords.Process);
session.Source.Kernel.ProcessStart += data =>
{
    // data.ProcessID, data.ParentID, data.ImageFileName, data.CommandLine
};
session.Source.Process();   // bloque jusqu'à l'arrêt : l'exécuter dans
Task.Run
```

L'événement ne fournit que le nom du fichier: le chemin complet s'obtient par `Process.GetProcessById(pid).MainModule?.FileName` dans un `try/catch` (accès refusé possible, laisser `null`). Windows n'autorise qu'**une** session noyau à la fois: si `EnableKernelProvider` échoue, basculer sur le repli.

**Repli (WMI)**, paquet `System.Management`:

```text
var query = new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace");
using var watcher = new ManagementEventWatcher(query);
watcher.EventArrived += (s, e) =>
{
    int pid = Convert.ToInt32(e.NewEvent["ProcessID"]);
    int ppid = Convert.ToInt32(e.NewEvent["ParentProcessID"]);
    string name = (string)e.NewEvent["ProcessName"];
};
watcher.Start();
```

`ProcessSensor` construit l'événement: `StartTimeUtc` vient de `Process.GetProcessById(pid).StartTime.ToUniversalTime()` (processus déjà terminé : ignorer). **Cette date est indispensable**: D10 la vérifie avant de suspendre un processus (11.5). `IsSystem` vaut `true` si l'image est sous `%WINDIR%`.

## 16.5 Capteur de fichiers

- Un `FileSystemWatcher` par dossier à surveiller: `Documents`, `Desktop`, `Downloads`, `Pictures` de chaque profil de `C:\Users`, plus `C:\jarvis-lab` s'il existe.

```text
IncludeSubdirectories = true , InternalBufferSize = 65536 , NotifyFilter =
FileName | DirectoryName | LastWrite | Size .
```

- Dossiers ignorés: `\.git\`, `\node_modules\`, `\bin\`, `\obj\`, `$Recycle.Bin`, les dossiers de jArvIs.
- **Regroupement**: plusieurs `Changed` du même fichier en moins de 500 ms ne donnent qu'un `FileModified`.
- Un fichier créé qui a un flux `Zone.Identifier` avec `ZoneId=3` donne en plus un `FileDownloaded` (lire le flux **1 seconde après** la création, le temps que le navigateur l'écrive) avec `HostUrl` et `ReferrerUrl`.
- L'événement `Error` du watcher (débordement du tampon) journalise un avertissement.
- Les événements de fichier **n'indiquent pas le processus auteur** (limite connue du `FileSystemWatcher`); D06 traite ce point (chapitre 20).

## 16.6 Capteur de registre

Interrogation toutes les 5 secondes (plus simple et plus sûre que les notifications). Clés suivies, dans la vue 64 bits (`RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,` `RegistryView.Registry64)`):

- `Software\Microsoft\Windows\CurrentVersion\Run` et `RunOnce`, sous `HKLM` et sous chaque profil utilisateur de `Registry.Users`;
- `Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Run` (HKLM);
- `Software\Microsoft\Windows NT\CurrentVersion\Winlogon` (valeurs `Shell` et `Userinit`);

```text
Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options
```

- (valeur `Debugger` de chaque sous-clé). À chaque tour: lire toutes les valeurs, comparer au tour précédent, publier un `RegistryValueSet` par valeur ajoutée ou modifiée (le premier tour sert de référence: aucun événement). `Path` = l'exécutable visé, extrait de la valeur (premier chemin entre guillemets, sinon texte jusqu'à.exe). Le registre ne dit pas quel processus a écrit la valeur: c'est la corrélation par chemin (13.3) qui relie la clé au programme.

## 16.7 Détecteur BehaviorDetector

| RuleId | Gravité | Confiance | Condition |
| --- | --- | --- | --- |
| D02-PROC-MASQUERADE | High | 0,9 | nom de processus protégé (10.5) mais image hors de System32, SysWOW64 ou du dossier Windows |
| D02-PROC-OFFICE-SHELL | High | 0,8 | parent winword, excel, powerpnt, outlook ou onenote, et enfant cmd, powershell, pwsh, wscript, cscript, mshta, rundll32 ou regsvr32 |
| D02-PROC-ENCODED-POWERSHELL | Medium | 0,6 | powershell ou pwsh avec -enc ou -encodedcommand dans la ligne de commande |
| D02-PROC-RISKY-LOCATION | Low | 0,4 | image sous \AppData\Local\Temp\, \Downloads\ ou \AppData\Roaming\ (mais pas \AppData\Local\Programs\, où s'installent des logiciels légitimes) |
| D02-RUN-KEY-ADDED | Medium, ou High si le programme visé est dans un emplacement à risque | 0,6 ou 0,8 | nouvelle valeur dans une clé Run ou RunOnce |
| D02-WINLOGON-MODIFIED | High | 0,9 | Shell différent de explorer.exe ou Userinit différent de C:\Windows\system32\userinit.exe, (comparaison sans casse) |
| D02-IFEO-DEBUGGER | High | 0,8 | valeur Debugger ajoutée sous Image File Execution Options |

Demande au Pilier A: dans ProtectedTargets (10.5), l'emplacement valide d' explorer.exe est le dossier Windows lui-même, en plus de System32 et SysWOW64.

## 16.7 Détecteur `BehaviorDetector`

## 16.8 Étapes

1. Jour 1 (risque R2): programme de test dans la VM qui ouvre une session ETW et affiche chaque démarrage de processus; sinon, version WMI. Le résultat est écrit dans une issue `[QUESTION] R2`.
2. Jour 2: `IProcessSource`, les deux sources, `ProcessSensor`; premier `BehaviorDetector` avec les règles `D02-PROC-*`.
3. Jour 3: `FileSensor`, `RegistrySensor`, règles `D02-RUN-KEY-ADDED`, `D02-WINLOGON-MODIFIED`, `D02-IFEO-DEBUGGER`.
4. Enregistrer les capteurs et le détecteur dans `ServiceRegistration.cs`.

## 16.9 Tests et « Terminé »

- règles du tableau 16.7: un test par ligne avec un événement fabriqué à la main (pas de vrai processus);
- `svchost.exe` lancé depuis `Downloads`: `D02-PROC-MASQUERADE`; le vrai `svchost.exe` de `System32`: aucun finding;
- regroupement des `Changed`; ignorance des dossiers exclus;
- registre: valeur ajoutée détectée, premier tour sans événement, valeur modifiée détectée;
- manuel, dans la VM: lancer un programme, créer un fichier dans `Documents`, ajouter une valeur `Run` dans le profil de l'utilisateur: les trois événements arrivent dans le journal;
- **Terminé** quand les trois capteurs fonctionnent dans la VM **sous le compte SYSTEM** (service installé) et pas seulement en console.

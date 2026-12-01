# 20. D06 Bouclier anti-ransomware: JArvIs.Sensors/D06

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier C.** Branche: `feature/d06-bouclier-ransomware`. Livraison: Jour 3 (détecteur) et Jour 4 (attribution du processus et simulateur).

## 20.1 Objectif

Reconnaître le comportement d'un ransomware: **beaucoup de fichiers existants réécrits ou renommés en peu de temps, avec un contenu qui ressemble à du chiffré**, puis identifier le processus responsable pour que D10 le **suspende**. Limite à annoncer: les fichiers déjà chiffrés avant la suspension ne sont pas restaurés (la restauration n'est pas dans le périmètre).

## 20.2 Fichiers

```text
JArvIs.Sensors/D06/
├─ RansomwareDetector.cs      IDetector (ModuleCode "D06"), deux étapes
(20.3)
├─ ActivityWindow.cs          fenêtre glissante de 10 secondes
├─ EntropySampler.cs          échantillonne les fichiers modifiés
├─ IoSampler.cs               attribue l'activité à un processus
└─ ServiceRegistration.cs     (partagé avec D02, D03, D07)
tools/RansomSim/              simulateur inoffensif (20.6)
```

L'horloge passe par `TimeProvider` (injecté) pour que les tests n'attendent pas vraiment 10 secondes.

## 20.3 Détecteur en deux étapes

**Étape 1**: le détecteur traite `FileModified` et `FileRenamed` (les `FileCreated` purs sont **ignorés**: copier un dossier ne crée pas d'alerte). Il garde les événements des 10 dernières secondes. Seuil de **candidature**: au moins **30** événements répartis sur au moins **3 dossiers différents**.

Un candidat devient une alerte si **l'une** de ces deux conditions est vraie:

- **condition d'entropie**: sur les 10 derniers fichiers modifiés, au moins 60 % ont une entropie supérieure ou égale à 7,5 bits par octet (lecture des 64 premiers Ko avec `FileShare.ReadWrite | FileShare.Delete`, fichiers illisibles ignorés);
- **condition d'extension**: au moins 20 renommages, dont au moins 80 % vers la même nouvelle extension. C'est cette double exigence (pas seulement le nombre de fichiers) qui évite de déclarer ransomware une sauvegarde, une compilation ou un `git checkout`. À l'alerte, le détecteur **publie** un événement `MassFileActivity` (`IEventPublisher`), avec les clés `FileCount`, `WindowSeconds`, `DistinctFolders`, `EntropyRatio` (de 0 à 1), `NewExtension` (vide si la condition d'extension est fausse), et `ProcessId` si l'attribution a réussi (20.4). Délai de repos: 30 secondes entre deux alertes. **Étape 2**: le même détecteur traite `MassFileActivity` et renvoie le finding `D06-MASS-MODIFY`, gravité **Critical**, avec la confiance:

```text
confiance = 0,6 + 0,2 (si EntropyRatio >= 0,6) + 0,2 (si NewExtension n'est
pas vide)
```

Exemples: entropie et extension réunies: 1,0, score 85, action automatique (suspension du processus); une seule condition: 0,8, score 68, demande de confirmation. L'événement publié passe par le répartiteur avant d'arriver à l'étape 2, ce qui lui donne un `Id` connu du cache: c'est pourquoi les deux étapes existent.

## 20.4 Attribution du processus

Le `FileSystemWatcher` ne dit pas qui écrit (16.5). `IoSampler` mesure toutes les 2 secondes le total d'octets écrits par chaque processus accessible:

```text
[StructLayout(LayoutKind.Sequential)]
private struct IoCounters
{
    public ulong ReadOperationCount, WriteOperationCount,
OtherOperationCount;
    public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
}
[DllImport("kernel32.dll", SetLastError = true)]
private static extern bool GetProcessIoCounters(IntPtr process, out
IoCounters counters);
```

Le handle s'obtient avec `OpenProcess(0x1000, false, pid)` (droit `PROCESS_QUERY_LIMITED_INFORMATION`), fermé avec `CloseHandle`. À l'alerte, le candidat est le processus dont `WriteTransferCount` a le **plus augmenté** sur les 10 dernières secondes; si cette augmentation est inférieure à 1 Mo, **pas d'attribution** (`ProcessId` absent, le finding reste utile mais D10 ne pourra pas suspendre). L'attribution est une estimation: le résultat est écrit dans `Data["Attribution"]` (`io-counters`).

## 20.5 Étapes

1. Jour 3: `ActivityWindow`, `EntropySampler`, `RansomwareDetector` (sans attribution), tests unitaires avec événements fabriqués.
2. Jour 4: `IoSampler`, simulateur, essai complet dans la VM.
3. Enregistrer les classes dans `ServiceRegistration.cs`.

## 20.6 Simulateur `tools/RansomSim`

Petit programme console, **inoffensif par construction**, utilisé uniquement dans la VM:

1. refuse de démarrer si le dossier cible n'est pas sous `C:\jarvis-lab\` ou ne contient pas un fichier `JARVIS-LAB.marker`;
2. crée 150 fichiers texte `doc001.txt` à `doc150.txt` répartis dans 5 sous-dossiers, avec des phrases quelconques;
3. attend un appui sur une touche, puis, à raison d'environ 30 fichiers par seconde, **réécrit** chaque fichier avec des octets aléatoires et le renomme en `.locked`;
4. s'arrête et affiche le nombre de fichiers traités, y compris s'il est suspendu puis repris (c'est ainsi qu'on voit que D10 l'a stoppé: le compteur n'avance plus). Création: `dotnet new console -n RansomSim -o tools/RansomSim`, `dotnet sln add` `tools/RansomSim`.

## 20.7 Tests et « Terminé »

- 29 événements: pas d'alerte; 30 événements dans 3 dossiers sans entropie ni extension: pas d'alerte; 30 événements avec entropie: alerte à confiance 0,8; avec entropie et extension: 1,0;
- événements espacés de plus de 10 secondes: pas d'alerte;
- 200 `FileCreated`: pas d'alerte;
- repos de 30 secondes entre deux alertes;
- manuel, dans la VM: lancer `RansomSim`: alerte en moins de 10 secondes, processus suspendu, compteur figé (scénario S3);
- **Terminé** quand S3 passe trois fois de suite après restauration de l'instantané `propre-depart`.

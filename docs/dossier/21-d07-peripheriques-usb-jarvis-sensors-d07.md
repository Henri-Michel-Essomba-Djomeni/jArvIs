# 21. D07 Périphériques USB: JArvIs.Sensors/D07

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier C.** Branche: `feature/d07-peripheriques-usb`. Livraison: Jour 4.

## 21.1 Objectif et limite assumée

Analyser un support amovible dès son insertion. **Limite à annoncer**: empêcher l'accès à la clé avant l'analyse demande un pilote ou une stratégie de groupe Windows, ce qui est hors périmètre (chapitre 2.3). jArvIs analyse donc **immédiatement après** l'insertion, met en quarantaine les fichiers dangereux (D10, qui sait traiter un autre volume, 11.4) et prévient l'utilisateur.

## 21.2 Fichiers

```text
JArvIs.Sensors/D07/
├─ UsbSensor.cs        ISensor
├─ UsbDetector.cs      IDetector (ModuleCode "D07")
└─ ServiceRegistration.cs   (partagé avec D02, D03, D06)
```

## 21.3 Capteur

Écoute WMI de l'arrivée d'un volume: `SELECT * FROM Win32_VolumeChangeEvent WHERE` `EventType = 2` (`ManagementEventWatcher`, propriété `DriveName`, par exemple `E:`). On ne garde que les lecteurs dont `new DriveInfo(name).DriveType` vaut `Removable` (limite : certains disques externes USB sont vus comme `Fixed` et ne sont pas analysés). L'événement `DeviceArrived` reçoit `Root` (`E:\`), `DriveLetter`, `VolumeLabel`, `FileSystem` et `SerialNumber` (propriété `VolumeSerialNumber` de `Win32_LogicalDisk` pour ce lecteur).

## 21.4 Détecteur

Parcours du support à partir de `Data["Root"]`: profondeur 3 au maximum, 2 000 entrées au maximum, 30 secondes au maximum. Le détecteur travaille sur `Root` et non sur la lettre: cela permet de tester avec un dossier ordinaire.

| RuleId | Gravité | Confiance | Condition |
| --- | --- | --- | --- |
| D07-AUTORUN | Medium | 0,6 | fichier autorun.inf à la racine |
| D07-ROOT-EXECUTABLE | Low | 0,4 | exécutable (.exe.scr.com.bat.cmd.vbs.js.ps1) à la racine |
| D07-DOUBLE-EXT | High | 0,8 | nom de type photos.jpg.exe (extension de document puis extension exécutable) |
| D07-LNK-HIDDEN-FOLDER | Medium | 0,6 | au moins un raccourci.lnk et au moins un dossier caché (attribut Hidden) à la racine: motif classique des vers sur clé USB |
| D07-UNKNOWN-DEVICE | Low | 0,2 | numéro de série absent de config/trusted-devices.json (liste JSON de chaînes, modifiée par un administrateur) |

En plus des findings, le détecteur publie un `ScanRequested` pour chaque fichier à extension analysable (liste du 15.2), **100 fichiers au maximum**, afin que D01 les analyse.

## 21.5 Tests et « Terminé »

- dossier de test contenant `autorun.inf`: `D07-AUTORUN`; `photos.jpg.exe`: `D07-DOUBLE-EXT`; un `.lnk` avec un dossier caché: `D07-LNK-HIDDEN-FOLDER`;
- dossier de 5 000 fichiers: le parcours s'arrête à 2 000 entrées sans erreur;
- plus de 100 exécutables: exactement 100 `ScanRequested`;
- numéro de série présent dans `trusted-devices.json`: pas de `D07-UNKNOWN-DEVICE`;
- **Terminé** quand le scénario S4 du chapitre 29 passe (insertion simulée avec `EventInjector`, car une VM ne reçoit pas toujours une vraie clé amovible).

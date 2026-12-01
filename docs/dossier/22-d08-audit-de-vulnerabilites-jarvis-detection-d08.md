# 22. D08 Audit de vulnérabilités: JArvIs.Detection/D08

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier B.** Branche: `feature/d08-audit-systeme`. Livraison: Jour 4.

## 22.1 Objectif

Contrôler la configuration de la machine et **recommander** des corrections. D08 ne modifie jamais rien lui-même. Ses findings n'ouvrent jamais d'incident (13.3): ce sont des constats, pas des attaques.

## 22.2 Fichiers

```text
JArvIs.Detection/D08/
├─ AuditEngine.cs         exécute les contrôles, produit un AuditReport
├─ IAuditCheck.cs         un contrôle = une classe
├─ Checks/                une classe par contrôle (22.3)
├─ Sources/IRegistryReader.cs, IWmiReader.cs   (accès machine, simulables
dans les tests)
├─ AuditDetector.cs       IDetector (ModuleCode "D08"), gère AuditRequested
├─ AuditIpcHandler.cs     IIpcHandler : RunAudit (non administrateur)
└─ ServiceRegistration.cs
rules/min-versions.json   versions minimales des logiciels courants
public enum AuditStatus { Pass, Warn, Fail, Unknown }
public sealed record AuditItem(string Id, string Title, AuditStatus Status,
    Severity Severity, string Detail, string Recommendation);
public sealed record AuditReport(DateTimeOffset GeneratedAt,
IReadOnlyList<AuditItem> Items);
```

## 22.3 Les 12 contrôles (définitifs)

| Id | Source | Réussite | Sinon |
| --- | --- | --- | --- |
| D08-FIREWALL | registre HKLM\SYSTEM\CurrentControlSet\Services\Shar edAccess\Parameters\FirewallPolicy\DomainPr ofile, StandardProfile, PublicProfile, valeur EnableFirewall | égale à 1 pour les trois profils | Fail, High |
| D08-DEFENDER | WMI root\Microsoft\Windows\Defender, classe MSFT_MpComputerStatus: RealTimeProtectionEnabled, AntivirusSignatureLastUpdated | protection active et signatures de moins de 7 jours | protection inactive: Fail, High; signatures anciennes: Warn, Medium; classe absente (autre antivirus): Unknown |
| D08-UAC | registre HKLM\SOFTWARE\Microsoft\Windows\CurrentVers ion\Policies\System, valeur EnableLUA | égale à 1 | Fail, High |
| D08-SMB1 | registre HKLM\SYSTEM\CurrentControlSet\Services\Lanm anServer\Parameters, valeur SMB1 | égale à 0 | égale à 1: Fail, High; absente: Unknown |
| D08-RDP | registre HKLM\SYSTEM\CurrentControlSet\Control\Termi nal Server, valeur fDenyTSConnections | égale à 1 (bureau à distance désactivé) | Warn, Medium |
| D08-GUEST | WMI Win32_UserAccount où LocalAccount = TRUE et Name = 'Guest' | compte désactivé | Warn, Medium |
| D08-UPDATES | WMI Win32_QuickFixEngineering, plus récente InstalledOn | moins de 60 jours | Warn, Medium; date illisible: Unknown |
| D08-BITLOCKER | WMI root\CIMV2\Security\MicrosoftVolumeEncrypti on, Win32_EncryptableVolume du lecteur C:, ProtectionStatus | égal à 1 | Warn, Low; espace de noms absent: Unknown |
| D08-AUTOLOGON | registre HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon: AutoAdminLogon et DefaultPassword | pas de connexion automatique avec mot de passe stocké | Fail, High |
| D08-ADMINS | System.DirectoryServices.AccountManagement, groupe local Administrators | 2 membres ou moins | Warn, Low |
| D08-OUTDATED-SOFTWARE | clés Uninstall (vues 64 et 32 bits de HKLM) comparées à rules/min-versions.json | aucun logiciel sous la version minimale | un Warn, Medium par logiciel |
| D08-RUN-RISKY | clés Run de HKLM et des profils (16.6) | aucune entrée vers un emplacement à risque | Warn, Medium |

rules/min-versions.json associe un nom de logiciel à une version minimale (par exemple navigateur, lecteur PDF, archiveur). Aucune version n'est écrite dans ce document: le Pilier B les relève sur les sites des éditeurs au Jour 4 et indique la date de relevé dans le fichier. Ne jamais deviner un numéro de version.

## 22.4 Déroulé

1. `AuditEngine.RunAsync` exécute les 12 contrôles l'un après l'autre, chacun dans un `try/catch` (échec = `Unknown` avec le message d'erreur en `Detail`), 60 secondes au maximum au total.
2. Le rapport est écrit dans `Logs\audit-<aaaammjj-hhmmss>.json` et conservé en mémoire (dernier rapport).
3. `AuditDetector` (événement `AuditRequested`) renvoie un finding par contrôle `Fail` ou `Warn`: `RuleId` = l' `Id` du contrôle, gravité du tableau, confiance 1,0 pour `Fail` et 0,5 pour `Warn`.
4. `RunAudit` (interface) lance l'audit et renvoie le rapport complet, **y compris les contrôles réussis**.
5. `MaintenanceWorker` publie un `AuditRequested` une fois par jour (9.3).

## 22.5 Tests et « Terminé »

- chaque contrôle avec de faux `IRegistryReader` et `IWmiReader`: un test « réussite », un test « échec », un test « donnée absente »;
- une exception dans un contrôle donne `Unknown` sans arrêter les autres;
- les findings d'audit n'ouvrent jamais d'incident (test avec le corrélateur);
- le rapport JSON est écrit et relisible;
- **Terminé** quand le scénario S7 du chapitre 29 affiche dans l'interface un rapport où au moins un contrôle échoue volontairement (par exemple pare-feu désactivé dans la VM).

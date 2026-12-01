# 11. Moteur de réponse (domaine D10): JArvIs.Response

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier A.** Branches: `feature/d10-reponse-quarantaine`, `feature/d10-reponse-blocage-reseau`, `feature/d10-reponse-retour-arriere`. Livraison: Jour 3.

## 11.1 Objectif

Exécuter les actions décidées, **toujours** de façon journalisée et, quand c'est possible, réversible. D10 est le domaine qui transforme jArvIs d'un détecteur en un agent.

## 11.2 Fichiers

```text
JArvIs.Response/
├─ Responder.cs                     implémente IResponder
├─ Safety/PreconditionChecker.cs    vérifications avant toute action
├─ Quarantine/QuarantineStore.cs
├─ Quarantine/QuarantineCrypto.cs   chiffrement AES-GCM
├─ Quarantine/QuarantineKeyStore.cs clé protégée par DPAPI
├─ Processes/ProcessController.cs
├─ Processes/NativeMethods.cs
├─ Network/FirewallController.cs
└─ ServiceRegistration.cs
```

Paquet: `dotnet add src/JArvIs.Response package` `System.Security.Cryptography.ProtectedData.`

## 11.3 Déroulé de `ExecuteAsync`

1. Module D10 activé? Sinon résultat `Success=false`, message « module désactivé ».
2. `PreconditionChecker`: cible protégée (10.5)? cooldown actif? l'action exige-t-elle une confirmation (`TerminateProcess` toujours)? Si oui et `ConfirmedByUser` faux: refus.
3. Exécution de l'action (11.4 à 11.6).
4. Enregistrement dans la table `actions` avec les données de retour arrière (`undo_data_json`) et une entrée de journal.
5. Retour d'un `ActionResult`.

## 11.4 Quarantaine

**Isoler** (`QuarantineFile`):

1. Vérifier que le fichier existe, calculer son SHA-256; refuser au-delà de 200 Mo (message explicite).
2. Générer un `Guid` `id`. Tenter de **déplacer** le fichier vers `Quarantine\<id>.raw` avec `File.Move`: sur le même volume, c'est un simple renommage, qui marche **même si le programme est en cours d'exécution**.
3. Si le déplacement échoue (autre volume, par exemple une clé USB): copier le fichier, puis essayer de supprimer l'original. Si la suppression échoue (fichier verrouillé), **annuler** (supprimer la copie), et renvoyer `Success=false` avec le message « fichier verrouillé, un processus l'utilise ». L'interface proposera alors `TerminateProcess`, sur confirmation.
4. Chiffrer `<id>.raw` en `<id>.jqr`: en-tête `JQR1` (4 octets) + nonce 12 octets + tag 16 octets + contenu chiffré, avec `new AesGcm(key, 16)`. Vérifier qu'on retrouve le même SHA-256 en déchiffrant, puis supprimer le `.raw`.
5. Clé AES de 32 octets, générée au premier usage, stockée dans `Config\quarantine.key` après `ProtectedData.Protect(...,` `DataProtectionScope.LocalMachine).`
6. Insérer la ligne dans la table `quarantine`. Poser les droits du dossier (8.2). **Restaurer** (`Restore`, donc `UndoAsync`): déchiffrer vers le chemin d'origine; s'il est occupé, utiliser `<nom>.restauré-<aaaammjjhhmmss>`; comparer le SHA-256; renseigner `restored_at`. Si le fichier `.jqr` a été altéré, le tag GCM échoue: on l'affiche comme «fichier de quarantaine corrompu ».

## 11.5 Processus

- `SuspendProcess` et son retour arrière (reprise) utilisent `NtSuspendProcess` /`NtResumeProcess` de `ntdll.dll`; droit d'accès `PROCESS_SUSPEND_RESUME` (0x0800).
- La cible est écrite `pid:<n>;start:<horodatage UTC>`. **Avant d'agir, on vérifie que le processus a toujours cette date de démarrage** (un PID peut être réutilisé par un autre programme).
- `TerminateProcess`: `Process.Kill(entireProcessTree: true)`, uniquement avec `ConfirmedByUser`, **non réversible** (son `UndoAsync` renvoie un échec explicite).

```text
internal static class NativeMethods
{
    public const uint ProcessSuspendResume = 0x0800;
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint access, bool inheritHandle,
int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr handle);
    [DllImport("ntdll.dll")]
    public static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")]
    public static extern int NtResumeProcess(IntPtr processHandle);
}
```

## 11.6 Blocage réseau

- Cible: une adresse IP. On la valide avec `IPAddress.TryParse` puis on **refuse** les adresses locales: loopback, privées (10.x, 172.16 à 172.31, 192.168.x), lien-local (169.254.x), multicast. Cela empêche l'agent de couper la machine de son propre réseau.
- Règle pare-feu sortante nommée `jArvIs-block-<actionId>`, créée avec `netsh` lancé par `ProcessStartInfo` (liste `ArgumentList`, `UseShellExecute=false`, jamais de chaîne de commande assemblée): `netsh advfirewall firewall add rule` `name=jArvIs-block-<actionId> dir=out action=block remoteip=<ip>.`
- Retour arrière: `netsh advfirewall firewall delete rule name=jArvIs-block-<actionId>`.
- `MaintenanceWorker` supprime les règles `jArvIs-block-*` vieilles de plus de 24 h.

## 11.7 Orchestration côté service (`ResponseWorker`, Pilier A)

- Pour chaque `DecisionResult` dont l'action n'est pas seulement `Observe`: si confirmation requise, insérer dans `pending_confirmations` (statut `pending`) et envoyer `ConfirmationRequired` à l'interface; sinon exécuter les actions dans l'ordre `SuspendProcess`, `BlockConnection`, `QuarantineFile`.
- **Détermination des cibles**: fichier = `Incident.SubjectPath`; processus = `Incident.SubjectProcessId`; IP = adresses distinctes publiques des événements `ConnectionOpened` de l'incident dont `ProcessId` correspond (via `RecentEvents`, champ `Data["RemoteAddress"]`).
- **Preuves**: après exécution, écrire `Logs\evidence\<incidentId>.json` contenant l' `IncidentReport` complet et les SHA-256.
- `UserDecision` approuvée: on exécute les mêmes actions avec `ConfirmedByUser=true`; refusée: statut `refused` et ligne `false_positive` dans `feedback` (alimente le chapitre 14).

## 11.8 Tests et « Terminé »

- Aller-retour quarantaine/restauration sur un fichier temporaire: SHA-256 identique, fichier d'origine absent entre les deux;
- Altération d'un `.jqr`: la restauration échoue proprement;
- Validation d'IP: `192.168.1.5`, `127.0.0.1`, `169.254.1.1` refusées, une IP publique acceptée;
- Cible protégée refusée; `TerminateProcess` sans confirmation refusée;
- Manuels, **dans la VM**: suspendre puis reprendre un petit programme compteur; créer puis retirer une règle pare-feu et la voir dans `wf.msc`;
- **Terminé** quand le scénario S1 du chapitre 29 (EICAR détecté, mis en quarantaine puis restauré depuis l'interface) fonctionne de bout en bout.

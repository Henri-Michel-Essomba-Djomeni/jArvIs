# 25. D12 Récupération de compte: JArvIs.Response/D12

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier E.** Branche: `feature/d12-recuperation-compte`. Livraison: Jour 5.

## 25.1 Ce que D12 est, et ce qu'il n'est pas

**D12 est** une procédure guidée et vérifiée qui permet à un **administrateur connecté** de réinitialiser le mot de passe d'un compte **local** après vérification de l'identité du propriétaire par deux facteurs (code PIN et code à usage unique), avec journalisation complète, limitation des essais et changement obligatoire du mot de passe à la prochaine ouverture de session. C'est aussi un guide des procédures officielles quand jArvIs ne peut pas aider.

**D12 n'est pas** un moyen de contourner l'écran de connexion, de deviner, casser ou lire un mot de passe, ni un outil qui fonctionne quand personne n'est connecté (chapitre 2.3). C'est la différence entre « récupérer l'accès d'un utilisateur légitime » et « contourner l'authentification »: notre produit fait le premier sans faciliter le second.

## 25.2 Fichiers

```text
JArvIs.Response/D12/
├─ RecoveryService.cs        logique d'enrôlement et de vérification
├─ RecoveryPolicy.cs         lit config/recovery.json
├─ PinHasher.cs              PBKDF2
├─ Totp.cs, Base32.cs        codes à usage unique (RFC 6238)
├─ RecoveryCodes.cs          codes de secours
├─ LocalAccountResetter.cs   réinitialisation du mot de passe
├─ OfficialProcedures.cs     procédures officielles (texte)
├─ RecoveryIpcHandler.cs     IIpcHandler : RecoveryEnroll, RecoveryVerify
(administrateur)
└─ ServiceRegistration.cs    (partagé avec D10 : chacun ajoute ses lignes)
JArvIs.Core/Storage/RecoveryRepository.cs   + IRecoveryRepository (tables
recovery_*, 12.3)
config/recovery.json   { "pinMinLength": 8, "maxAttempts": 3,
"lockoutMinutes": 15,
                         "totpToleranceSteps": 1, "forceChangeAtLogon": true
}
```

Paquet: `dotnet add src/JArvIs.Response package` `System.DirectoryServices.AccountManagement.`

## 25.3 Enrôlement (`RecoveryEnroll`)

Charge `{ "action": "status" | "enroll" | "regenerateCodes", "pin": "..." }`.

- `status` renvoie `{ enrolled, enrolledAt, unusedCodes }`;
- `enroll` (PIN d'au moins 8 caractères):
1. sel de 16 octets (`RandomNumberGenerator.GetBytes(16)`), empreinte du PIN:

```text
Rfc2898DeriveBytes.Pbkdf2(pin, salt, 600_000,
HashAlgorithmName.SHA256, 32) ;
```

2. secret TOTP de 20 octets (`RandomNumberGenerator.GetBytes(20)`), stocké après `ProtectedData.Protect(secret, null, DataProtectionScope.LocalMachine);`
3. **10 codes de secours** de 12 caractères (format `XXXX-XXXX-XXXX`, alphabet `ABCDEFGHJKLMNPQRSTUVWXYZ23456789`, tirés avec `RandomNumberGenerator.GetInt32`), stockés uniquement sous forme d'empreintes salées (PBKDF2, 100 000 itérations);
4. la réponse contient **une seule fois** l'adresse `otpauth://totp/jArvIs:<nom de la` `machine>?secret=<secret en Base32>&issuer=jArvIs&digits=6&period=30 (à` scanner dans une application d'authentification sur un **second appareil**) et les 10 codes en clair. Rien de cela n'est jamais journalisé ni conservé en clair;
- un nouvel `enroll` remplace tout l'enrôlement précédent. Limite à annoncer: la protection DPAPI de la machine empêche de lire le secret en volant le fichier de base, mais pas à un administrateur de cette machine (qui peut de toute façon réinitialiser des mots de passe).

## 25.4 Vérification et réinitialisation (`RecoveryVerify`)

```text
Charge { "account": "...", "pin": "...", "factor": "totp" | "code", "value":
```

`"...", "newPassword": "..." }` (`newPassword` facultatif).

1. **Verrouillage**: si le nombre d'échecs dans `recovery_attempts` sur les `lockoutMinutes` dernières minutes atteint `maxAttempts`, répondre `{ "error":` `"locked", "minutesLeft": n }` sans rien vérifier.
2. Vérifier le PIN (comparaison en temps constant: `CryptographicOperations.FixedTimeEquals`) **et** le second facteur: code TOTP (valeur du 25.7 pour le pas courant, plus ou moins `totpToleranceSteps`) ou code de secours non utilisé (`used_at` vide, puis renseigné).
3. Écrire une ligne dans `recovery_attempts` (succès ou échec) et une entrée de journal (catégorie `Recovery`). **Jamais** le PIN, les codes ou le mot de passe dans le journal.
4. Échec: répondre `{ "error": "invalid_credentials" }` **sans dire quel facteur est faux**.
5. Succès: chercher le compte avec `new PrincipalContext(ContextType.Machine)` et `UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName,` `account)`. Compte introuvable (par exemple un compte Microsoft ou un compte de domaine): renvoyer les procédures officielles (25.5). Les comptes système `DefaultAccount`, `WDAGUtilityAccount` et `Guest` sont refusés.
6. Appeler `user.SetPassword(motDePasse)`; si `forceChangeAtLogon`, `user.ExpirePasswordNow()`; puis `user.Save()`. Sans `newPassword`, jArvIs génère un mot de passe temporaire de 16 caractères (lettres et chiffres, `RandomNumberGenerator.GetInt32`), **affiché une seule fois** à l'administrateur et jamais stocké.
7. La réponse contient **toujours** cet avertissement: « Réinitialiser un mot de passe fait perdre l'accès aux fichiers chiffrés avec EFS par ce compte et aux mots de passe enregistrés dans Windows (gestionnaire d'identifiants, certificats personnels). BitLocker n'est pas concerné.»

## 25.5 Procédures officielles (texte affiché par l'interface)

1. **Compte Microsoft**: réinitialisation depuis un autre appareil sur la page de réinitialisation de mot de passe du compte Microsoft (`account.live.com/password/reset`);
2. **Compte local avec questions de sécurité**: lien « Réinitialiser le mot de passe » sur l'écran de connexion;
3. **Autre administrateur de la machine**: utiliser la fonction de ce chapitre ou la console «Gestion de l'ordinateur »;
4. **Clé de récupération BitLocker**: `aka.ms/myrecoverykey` (compte Microsoft) ou la clé imprimée ou enregistrée à l'activation;
5. **Sinon**: support du constructeur ou réinstallation de Windows. **À vérifier avant la soutenance**: que ces adresses répondent encore.

## 25.6 Code à usage unique (RFC 6238)

```text
public static string Compute(byte[] key, long counter)
{
    Span<byte> message = stackalloc byte[8];
    BinaryPrimitives.WriteInt64BigEndian(message, counter);
    byte[] hash = HMACSHA1.HashData(key, message);
    int offset = hash[^1] & 0x0F;
    int binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16)
               | (hash[offset + 2] << 8) | hash[offset + 3];
    return (binary % 1_000_000).ToString("D6");
}
// counter = secondes Unix / 30
```

`Base32.Encode` suit RFC 4648 (alphabet `ABCDEFGHIJKLMNOPQRSTUVWXYZ234567`, sans le caractère de remplissage =).

## 25.7 Tests et « Terminé »

- **vecteur officiel RFC 6238**: clé ASCII `12345678901234567890`, instant 59 s, donc compteur 1: le code sur 6 chiffres est `287082`;
- tolérance de plus ou moins un pas acceptée, deux pas refusés;
- PIN faux, second facteur faux, les deux faux: même réponse `invalid_credentials`;
- code de secours accepté une fois, refusé la deuxième;
- 3 échecs: verrouillé 15 minutes (avec `TimeProvider` simulé), puis de nouveau possible;
- recherche dans les lignes de journal: aucune ne contient le PIN, un code ou un mot de passe;
- compte inexistant ou non local: procédures officielles; compte `Guest` refusé;
- manuel, dans la VM: créer un compte local `jarvis-test`, s'enrôler, réinitialiser son mot de passe, ouvrir une session avec le mot de passe temporaire (changement obligatoire);
- **Terminé** quand le scénario S9 du chapitre 29 passe, cas nominal et cas de verrouillage.

Interface, garde-fous, planning, tests, soutenance. Les formats exacts de tous les messages entre l'interface et le service sont dans l'annexe F.

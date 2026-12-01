# 19. D05 Protection web: JArvIs.Detection/D05

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier E.** Branche: `feature/d05-protection-web`. Livraison: Jour 4. Profondeur 3 (simple) : D05 **juge des adresses web**, il n'intercepte pas la navigation.

## 19.1 Fichiers

```text
JArvIs.Detection/D05/
├─ UrlAnalyzer.cs         analyse une URL, renvoie des findings
├─ DomainTools.cs         domaine enregistrable, Levenshtein
├─ DomainLists.cs         charge les listes de rules/intel/
├─ UrlDetector.cs         IDetector (ModuleCode "D05"), gère UrlObserved et
FileDownloaded
├─ UrlIpcHandler.cs       IIpcHandler : CheckUrl (non administrateur)
└─ ServiceRegistration.cs
rules/intel/brands.txt              une marque (domaine) par ligne
rules/intel/bad-domains.txt         un domaine dangereux par ligne
rules/intel/two-level-suffixes.txt  co.uk, com.au, co.za, com.cm, co.cm...
```

Contenu initial de `brands.txt`: `google.com`, `microsoft.com`, `apple.com`, `paypal.com`, `facebook.com`, `instagram.com`, `whatsapp.com`, `amazon.com`, `netflix.com`, `orange.cm`, `mtn.cm`. L'équipe l'enrichit au Jour 4. Contenu initial de `bad-domains.txt`: des domaines fictifs de démonstration en `.example` (suffixe réservé, qui n'existe pas sur Internet).

## 19.2 Entrées

- `UrlObserved`: `Data["Url"]`;
- `FileDownloaded`: D05 analyse `Data["HostUrl"]` (et `ReferrerUrl` s'il existe): on juge ainsi **d'où vient le fichier**, un lien direct entre D02, D05 et D01;
- `CheckUrl` (interface, charge `{ "url": "...", "origin": "user" }`): publie un `UrlObserved` **et** renvoie le verdict immédiatement (mêmes règles de verdict qu'en 18.2). L'interface envoie `origin = clipboard` si l'utilisateur a activé la surveillance du presse-papiers (ce lecteur vit dans le processus de l'interface, car le service ne peut pas lire le presse-papiers de l'utilisateur).

## 19.3 Règles de UrlAnalyzer

Une URL invalide ou sans hôte ne produit aucun finding. Le domaine enregistrable est formé des deux derniers libellés de l'hôte, ou des trois derniers si les deux derniers sont dans two-level-suffixes.txt. Limite connue: la vraie liste des suffixes publics n'est pas embarquée (évolution V2).

| RuleId |   | Gravité | Confiance | Condition |
| --- | --- | --- | --- | --- |
| D05-BAD-DOMAIN |   | Critical | 1,0 | domaine enregistrable ou parent dans bad-domains.txt |
| D05-LOOKALIKE |   | High | 0,8 | un libellé du domaine (le libellé entier ou chacune de ses parties séparées par -) est à distance de Levenshtein de 1 ou 2 d'une marque, sans lui être égal |
| D05-BRAND-IN-HOST |   | High | 0,7 | une partie du libellé est exactement une marque, mais le domaine enregistrable n'est pas celui de cette marque (exemple: paypal-secure-login.example) |
| D05-HOST-IP |   | Medium | 0,6 | l'hôte est une adresse IP |
| D05-PUNYCODE |   | Medium | 0,6 | un libellé commence par xn-- |
| D05-NO-HTTPS |   | Low | 0,3 | schéma http (sauf localhost) |
| D05-MANY-SUBDOMAINS |   | Low | 0,3 | 5 libellés ou plus dans l'hôte |
| D05-SHORTENER |   | Low | 0,3 | raccourcisseur d'URL connu (liste de 18.3) |
| D05-SUSPICIOUS-TLD |   | Low | 0,3 | extension parmi:.zip,.mov,.top,.xyz,.click,.gq,.tk,.work,.country |
| D05-LOGIN-KEYWORDS |   | Low | 0,3 | le chemin contient login, verify, secure, update, account ou password et le domaine n'est pas une marque exacte |

La distance de Levenshtein est calculée sur des chaînes en minuscules; on ignore les libellés de moins de 5 caractères pour éviter les faux positifs.

## 19.3 Règles de `UrlAnalyzer`

## 19.4 Tests et « Terminé »

```text
https://microsooft-login.example/verify : D05-LOOKALIKE ;
https://paypal-secure-login.example/ : D05-BRAND-IN-HOST ;
```

- `https://www.microsoft.com/fr-fr` et `https://mail.google.com`: aucun finding Medium ou plus;
- `http://203.0.113.50/login`: `D05-HOST-IP`, `D05-NO-HTTPS`, `D05-LOGIN-KEYWORDS`;
- `https://xn--80ak6aa92e.example`: `D05-PUNYCODE`;
- Levenshtein: tableau de paires connues; domaine enregistrable pour `mail.exemple.co.uk` donne `exemple.co.uk`;
- **Terminé** quand le scénario S6 du chapitre 29 fonctionne depuis l'interface et que `FileDownloaded` avec `HostUrl` d'un domaine de la liste produit un finding.

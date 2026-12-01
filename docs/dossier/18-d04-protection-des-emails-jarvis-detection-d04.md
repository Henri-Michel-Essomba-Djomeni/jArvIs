# 18. D04 Protection des emails: JArvIs.Detection/D04

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier E.** Branche: `feature/d04-analyse-email`. Livraison: Jour 3. Profondeur 3 (simple): D04 analyse des **fichiers.eml**, il ne se branche pas sur une vraie messagerie.

## 18.1 Fichiers

```text
JArvIs.Detection/D04/
├─ InboxWatcher.cs        ISensor : surveille JArvIsPaths.Inbox
├─ EmlAnalyzer.cs         analyse un .eml et renvoie des findings
├─ EmailDetector.cs       IDetector (ModuleCode "D04"), gère EmailDropped
├─ EmailIpcHandler.cs     IIpcHandler : AnalyzeEmail (non administrateur)
└─ ServiceRegistration.cs (partagé avec D01, D05, D08, D09)
samples/emails/phishing-demo.eml     à écrire à la main (domaines fictifs en
.example)
samples/emails/legit-demo.eml
```

Paquet: `dotnet add src/JArvIs.Detection package MimeKit`. Lecture: `var message =` `MimeMessage.Load(path);` (taille maximale 25 Mo).

## 18.2 Déroulé

1. `InboxWatcher` surveille `*.eml` dans le dossier `inbox`. À chaque création: attendre que le fichier soit stable (3 essais à 500 ms), puis publier `EmailDropped` (`Path`).
2. `EmailDetector` appelle `EmlAnalyzer`. **Chaque pièce jointe** est écrite dans un sous-dossier `tmp\<guid>` de `JArvIsPaths.Root`, fait l'objet d'un `ScanRequested` (D01 l'analyse) puis le dossier est supprimé après 10 minutes. **Chaque lien** trouvé donne un `UrlObserved` avec `Origin = email` (D05 l'analyse).
3. `AnalyzeEmail` (interface, charge `{ "path": "..." }`) exécute la même analyse **sans** passer par le pipeline et renvoie `{ verdict, findings[] }`: `verdict` = `Dangereux` si un finding High ou Critical a une confiance d'au moins 0,7; `Suspect` si un finding Medium ou plus existe; sinon `Rien d'anormal`.

## 18.3 Règles de `EmlAnalyzer`

| RuleId | Gravité | Confiance | Condition |
| --- | --- | --- | --- |
| D04-AUTH-FAIL | High | 0,7 | l'en-tête Authentication-Results contient spf=fail, dkim=fail ou dmarc=fail |
| D04-SPOOF-REPLYTO | Medium | 0,6 | domaine de Reply-To différent de celui de From |

| RuleId |   | Gravité | Confiance | Condition |
| --- | --- | --- | --- | --- |
| D04-SPOOF-RETURNPATH |   | Low | 0,4 | domaine de Return-Path différent de celui de From |
| D04-DISPLAY-NAME |   | Medium | 0,6 | le nom affiché contient une adresse e-mail dont le domaine n'est pas celui de l'adresse réelle |
| D04-LINK-MISMATCH |   | High | 0,8 | lien HTML dont le texte visible est une adresse web d'un autre domaine que la cible du lien |
| D04-LINK-IP |   | Medium | 0,6 | lien dont l'hôte est une adresse IP |
| D04-LINK-PUNYCODE |   | Medium | 0,6 | hôte contenant un libellé xn-- |
| D04-LINK-SHORTENER |   | Low | 0,3 | hôte dans: bit.ly, tinyurl.com, t.co, goo.gl, ow.ly, is.gd, cutt.ly |
| D04-ATTACH-DANGEROUS |   | High | 0,8 | pièce jointe.exe.scr.js.jse.vbs.vbe.wsf.hta.lnk.iso.img.bat.cmd.ps1.jar.msi |
| D04-ATTACH-DOUBLE-EXT |   | High | 0,9 | nom de type facture.pdf.exe: extension de document puis extension exécutable |
| D04-ATTACH-MACRO |   | Medium | 0,5 | pièce jointe.docm.xlsm.pptm |
| D04-URGENCY |   | Low | 0,3 | au moins 2 expressions de la liste rules/intel/urgency-words.txt (une par ligne, français et anglais: « urgent », « immédiatement », « compte suspendu », « vérifiez », « mot de passe », « action requise », « verify », « suspended », « password », etc.) |

Les liens HTML se lisent avec une expression régulière: <a\s+[^>]*href\s*=\s*["'] ([^"']+)["'][^>]*>(.*?)</a> (options IgnoreCase et Singleline), avec un délai maximal de 2 secondes (Regex avec matchTimeout) pour éviter qu'un e-mail piégé bloque le service. Le texte visible s'obtient en retirant les balises de la capture 2.

- phishing-demo.eml: au moins D04-LINK-MISMATCH, D04-ATTACH-DOUBLE-EXT et D04-URGENCY, verdict Dangereux;

## 18.4 Tests et « Terminé »

- `legit-demo.eml`: aucun finding de gravité Medium ou plus, verdict `Rien d'anormal` ;
- un test par règle avec un message fabriqué en mémoire (`MimeMessage` créé dans le test);
- un fichier non-.eml ou corrompu: verdict explicite, pas d'exception;
- une expression régulière sur un contenu pathologique de 5 Mo: s'arrête avant 3 secondes;
- **Terminé** quand le scénario S5 du chapitre 29 fonctionne depuis l'interface.

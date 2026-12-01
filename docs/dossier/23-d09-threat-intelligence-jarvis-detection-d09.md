# 23. D09 Threat intelligence: JArvIs.Detection/D09

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier B.** Branche: `feature/d09-threat-intel`. Livraison: Jour 4. **Dépendance**: la branche `feature/d01-hash-scanner` doit être fusionnée (D09 réutilise `FileHashService`).

## 23.1 Objectif

Savoir ce que le monde sait déjà d'un fichier ou d'une adresse IP: listes locales, et service en ligne optionnel. **On n'envoie jamais un fichier: seulement son SHA-256 ou une adresse IP publique.**

## 23.2 Fichiers

```text
JArvIs.Detection/D09/
├─ ThreatIntelDetector.cs   IDetector (ModuleCode "D09")
├─ IntelLists.cs            rules/intel/bad-ips.txt
├─ VirusTotalClient.cs      appels HTTP + lecture de la réponse
├─ RateLimiter.cs           quota par minute et par jour
└─ ServiceRegistration.cs
rules/intel/bad-ips.txt     une adresse par ligne (au départ : 203.0.113.50,
adresse de démonstration)
config/intel.json           { "virusTotalEnabled": true, "requestsPerMinute":
4, "requestsPerDay": 500 }
```

## 23.3 Entrées et règles

D09 traite `ProcessStarted` (si `IsSystem` est `false`), `FileDownloaded`, `ScanRequested` (hash du fichier via `FileHashService`) et `ConnectionOpened` (adresse distante **publique**).

| RuleId | Gravité | Confiance | Condition |
| --- | --- | --- | --- |
| D09-REP-BAD-IP | High | 0,9 | IP dans bad-ips.txt, ou service en ligne: au moins 3 moteurs la jugent malveillante |
| D09-REP-BAD-HASH | High | 0,9 | service en ligne: au moins 5 moteurs jugent le fichier malveillant |
| D09-REP-SUSPICIOUS | Medium | 0,5 | service en ligne: 1 à 4 moteurs |
| D09-REP-UNKNOWN | Low | 0,3 | service en ligne: fichier jamais vu (réponse 404) |
| D09-REP-CLEAN | Info | 1,0 | 0 malveillant, 0 suspect et au moins 30 moteurs (inoffensif ou non détecté); fait baisser le score de 20 (10.3) |

## 23.4 Service en ligne (optionnel)

- Aucune clé: D09 ne fait que les listes locales, sans erreur.
- La clé est dans la variable d'environnement **machine** `JARVIS_VT_KEY` (jamais dans le code, jamais sur Git): `setx /M JARVIS_VT_KEY "<clé>"` dans un terminal administrateur, puis redémarrer le service.
- Fichier: `GET https://www.virustotal.com/api/v3/files/<sha256>`; adresse: `GET` `https://www.virustotal.com/api/v3/ip_addresses/<ip>`; en-tête `x-apikey`. La réponse JSON contient `data.attributes.last_analysis_stats` avec `malicious`, `suspicious`, `harmless`, `undetected`.
- **Quota**: `RateLimiter` applique `requestsPerMinute` et `requestsPerDay` du fichier `intel.json`. Les valeurs ci-dessus sont celles du quota public gratuit **à vérifier sur le site du service avant le Jour 4**. Au-delà du quota, ou en cas d'erreur réseau ou de réponse 429: aucun finding, une ligne de journal au maximum toutes les 10 minutes.
- **Cache** dans la table `intel_cache` (12.3): `kind` = `hash` ou `ip`, `verdict` = `bad`, `suspicious`, `clean` ou `unknown`, `score` = nombre de moteurs malveillants. Durée de validité: 24 heures (1 heure pour `unknown`).
- Pour économiser le quota, une IP n'est interrogée en ligne que si le processus de la connexion n'est ni sous `%ProgramFiles%`, ni sous `%ProgramFiles(x86)%`, ni sous `%WINDIR%`.

## 23.5 Tests et « Terminé »

- lecture de `last_analysis_stats` avec de fausses réponses (`HttpMessageHandler` simulé): 0, 2 et 12 moteurs malveillants;
- réponse 404, 429, délai dépassé: pas d'exception, pas de finding (ou `D09-REP-UNKNOWN` pour 404);
- le cache évite un second appel; le quota est respecté (5e requête de la minute différée ou abandonnée);
- une IP privée n'est jamais envoyée;
- sans clé: `203.0.113.50` produit quand même `D09-REP-BAD-IP`;
- **Terminé** quand le scénario S2 du chapitre 29 contient `D09-REP-BAD-IP` dans l'incident (connexion injectée vers `203.0.113.50`).

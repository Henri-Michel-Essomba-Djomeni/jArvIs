# 2. Vision et périmètre

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 2.1 Vision

**jArvIs** est un agent de cybersécurité pour Windows qui réunit tout ce que fait un antivirus et y ajoute une capacité qu'un antivirus classique n'a pas: **comprendre le contexte avant d'agir**. Là où un antivirus compare un fichier à une liste de signatures connues, jArvIs se demande aussi: « même si je ne connais pas ce fichier, que fait-il exactement sur cette machine?», puis il évalue le risque, agit dans les limites qui lui sont accordées, et **explique sa décision** à l'utilisateur.

Écriture du nom: **jArvIs**. Le « A » et le « I » en majuscules symbolisent l'intelligence artificielle. Le nom est un clin d'œil à J.A.R.V.I.S. (Marvel). Il convient pour un projet académique; une commercialisation réelle imposerait un nom propre.

## 2.2 Les 12 domaines et leur profondeur de réalisation

Tous les domaines sont réalisés. Ils n'ont pas tous la même profondeur, et le prof doit le savoir: c'est une force de l'honnêteté du projet.

| Code | Domaine | Profondeur | Ce que la démo montre |
| --- | --- | --- | --- |
| D01 | Détection intelligente de malwares | 1: complet | Hash, règles, heuristiques sur un fichier inconnu |
| D02 | Surveillance comportementale | 1: complet | Processus, fichiers, registre observés en continu |
| D03 | Réseau et ports | 1: complet | Connexions et ports ouverts, activité inhabituelle |
| D10 | Réponse autonome aux incidents | 1: complet | Quarantaine, blocage, journal, retour arrière |
| D06 | Bouclier anti-ransomware | 2: ciblé | Détection de modification massive de fichiers |
| D07 | Périphériques (USB) | 2: ciblé | Analyse d'une clé avant autorisation d'accès |
| D08 | Audit de vulnérabilités | 2: ciblé | Rapport de mauvaises configurations avec corrections |
| D09 | Threat intelligence | 2: ciblé | Réputation de hash, IP, domaines |
| D11 | Assistant IA de sécurité | 2: ciblé | Explication des décisions en langage naturel |
| D12 | Récupération de compte | 2: ciblé | Procédure officielle guidée et vérifiée |
| D04 | Protection des emails | 3: simple | Analyse d'un fichier.eml fourni |
| D05 | Protection web | 3: simple | Vérification d'URL et liste de domaines dangereux |

## 2.3 Hors périmètre (décidé, non négociable)

- Pilote noyau (driver) écrit par nous;
- Extension de navigateur complète;
- macOS et Linux (l'architecture le permettra, nous ne le faisons pas);
- **Contournement de l'authentification Windows.** D12 guide l'utilisateur légitime dans les procédures officielles (clé de récupération, second appareil, administrateur).
- jArvIs ne casse, ne contourne et ne réinitialise jamais un mot de passe de lui-même:
- ce serait exactement le comportement d'une attaque.

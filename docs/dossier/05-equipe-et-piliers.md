# 5. Équipe et piliers

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

Cinq piliers, un par membre. Affectation proposée, modifiable par le responsable du dossier avant le démarrage (en cas de changement, on échange les noms dans ce tableau, rien d'autre ne bouge).

| Pilier | Contenu | Projets principaux | Membre |
| --- | --- | --- | --- |
| A: Fondations et décision | Core, service Windows, journal SQLite, Decision Engine, D10 réponse autonome | Core, Service, Decision, Response | Essomba |
| B: Détection | D01 malwares, D08 audit, D09 threat intelligence | Detection | Valdez |
| C: Surveillance | D02 comportement, D03 réseau, D06 ransomware, D07 USB | Sensors | Hugo |
| D: Intelligence | Corrélation, D11 assistant IA, Learning Engine, modèle de score | Intelligence, Learning | Raïssa |
| E: Interface et contenus | UI WPF, D04 email, D05 web, D12 récupération de compte | UI | Belviane |

**Dépendances.** Tous dépendent du Pilier A pour le Core. C'est pourquoi le Pilier A livre `JArvIs.Core` (contrats du 4.3) **dans les premières heures du Jour 1**: les autres piliers travaillent ensuite sur des contrats stables. Le Pilier A est aussi l'**intégrateur**: il fusionne `develop` vers `main`.

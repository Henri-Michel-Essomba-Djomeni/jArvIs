# 3. Décisions techniques figées

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

| Sujet | Décision | Remarque |
| --- | --- | --- |
| Langage | C# | Technologie déjà maîtrisée par l'équipe |
| Plateforme | .NET 10 (LTS) | .NET 8 n'est plus supporté à la date de ce dossier |
| Cible | Windows 10 et 11, 64 bits |   |
| Agent en arrière-plan | Service Windows (Worker Service) | Projet JArvIs.Service |
| Interface | WPF | Projet JArvIs.UI |
| Communication UI ↔ Service | Tube nommé (named pipe) | Aucun port réseau ouvert par notre propre agent |
| Flux d'événements interne | System.Threading.Channels |   |
| Stockage | SQLite (Microsoft.Data.Sqlite) | Journal, incidents, configuration |
| Observation système | ETW (Microsoft.Diagnostics.Tracing.TraceEvent), WMI (System.Management), FileSystemWatcher, API Windows réseau | Voir D02 et D03 |
| Règles de détection | Format YARA | Voir risque R1 ci-dessous |
| Score de risque | Règles pondérées (V1), puis modèle ML.NET (V2, optionnel) | L'IA ne décide pas seule |
| Explications en langage naturel | Appel à un modèle de langage via HTTP, avec repli hors-ligne par modèles de phrases | Clé dans une variable d'environnement |
| Tests | xUnit | Projet JArvIs.Tests |
| Gestion de version | Git, dépôt unique | Chapitre 6 |

**Risques techniques à lever au Jour 1.** Un document sans erreur doit nommer ses incertitudes.

- **R1: liaison YARA en C#.** Les bibliothèques.NET pour YARA sont des projets communautaires. Le Pilier B valide, le Jour 1, qu'une règle simple détecte le fichier EICAR depuis C#. En cas d'échec avant la fin du Jour 1, on bascule sur un moteur de règles maison (motifs d'octets et de chaînes lus depuis des fichiers de règles), avec la même interface `IRuleEngine`. L'architecture est prévue pour ce remplacement sans impact sur le reste.
- **R2: événements ETW.** Ils exigent des droits administrateur. Le Pilier C valide le Jour 1 la réception d'un événement de création de processus. Repli: observation par WMI.
- **R3: service de modèle de langage indisponible** (réseau, quota). D11 fonctionne toujours grâce au repli hors-ligne.

# 6. Dépôt Git et branches

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 6.1 Nom et structure

Dépôt unique nommé `jarvis-agent`.

```text
jarvis-agent/
├─ src/
│  ├─ JArvIs.Core/
│  ├─ JArvIs.Sensors/
│  ├─ JArvIs.Detection/
│  ├─ JArvIs.Intelligence/
│  ├─ JArvIs.Decision/
│  ├─ JArvIs.Response/
│  ├─ JArvIs.Learning/
│  ├─ JArvIs.Service/
│  └─ JArvIs.UI/
├─ tests/
│  └─ JArvIs.Tests/
├─ rules/            (fichiers de règles de détection)
├─ samples/          (fichiers de test inoffensifs, dont EICAR)
├─ docs/             (ce dossier et ses annexes)
├─ .gitignore
└─ README.md
```

## 6.2 Règles de nommage

- Tout en minuscules, sans accents, mots séparés par des tirets;
- Format: `type/domaine-description-courte`;
- Types autorisés: `feature/` (nouveauté), `fix/` (correction), `docs/` (documentation), `chore/` (outillage);
- Branches permanentes: `main` (versions stables, protégée) et `develop` (intégration).

## 6.3 Liste officielle des branches initiales

| Pilier | Branche | Contenu |
| --- | --- | --- |
| A | chore/initialisation-solution | Création de la solution et des projets (7.4) |
| A | feature/core-contrats | Types du 4.3 |
| A | feature/core-bus-evenements | Canaux d'événements |
| A | feature/core-journal-sqlite | Journal et base SQLite |
| A | feature/service-hote-windows | Service Windows et tube nommé |
| A | feature/decision-score-risque | Calcul du score et des décisions |
| A | feature/d10-reponse-quarantaine | Quarantaine et restauration |
| A | feature/d10-reponse-blocage-reseau | Blocage de connexion |
| A | feature/d10-reponse-retour-arriere | Annulation des actions |
| B | feature/d01-hash-scanner | Empreintes et réputation locale |
| B | feature/d01-moteur-regles | Règles YARA ou moteur maison |
| B | feature/d01-heuristiques-pe | Analyse statique des exécutables |
| B | feature/d08-audit-systeme | Audit de configuration |
| B | feature/d09-threat-intel | Réputation hash, IP, domaines |
| C | feature/d02-capteur-processus | Observation des processus |
| C | feature/d02-capteur-fichiers | Observation du système de fichiers |
| C | feature/d02-capteur-registre | Observation du registre |
| C | feature/d03-capteur-reseau | Connexions et ports |
| C | feature/d06-bouclier-ransomware | Modification massive de fichiers |
| C | feature/d07-peripheriques-usb | Analyse des périphériques |
| D | feature/intel-correlation | Regroupement en incidents |
| D | feature/d11-assistant-ia | Explications en langage naturel |
| D | feature/learning-modele-score | Modèle ML.NET (V2) |
| E | feature/ui-shell-wpf | Fenêtre principale et connexion au service |
| E | feature/ui-tableau-bord | Tableau de bord et alertes |
| E | feature/d04-analyse-email | Analyse de fichiers.eml |
| E | feature/d05-protection-web | Vérification d'URL |
| E | feature/d12-recuperation-compte | Récupération guidée |
| A | feature/tests-scenarios-demo | Scénarios de démonstration automatisés |

Toute autre branche doit être ajoutée à ce tableau par le responsable du dossier avant d'être créée.

## 6.4 Cycle de travail, étape par étape

1. Se placer sur `develop` à jour: `git checkout develop` puis `git pull`.
2. Créer sa branche, avec le nom exact du tableau: `git checkout -b feature/d01-hash-scanner`.
3. Travailler par petits commits. Format du message: `type(domaine): description`, par exemple `feat(d01): calcul SHA-256 des fichiers`. Types: `feat`, `fix`, `test`, `docs`, `refactor`, `chore`.
4. Avant de publier, récupérer les changements des autres: `git fetch`, puis `git merge` `origin/develop`, puis lancer `dotnet build` et `dotnet test`. Tout doit passer.
5. Publier: `git push -u origin feature/d01-hash-scanner`.
6. Ouvrir une pull request vers `develop`. Elle doit contenir: l'objectif, ce qui a été testé, la case « Terminé » de la fiche cochée.
7. Un autre membre relit et approuve. Le Pilier A fusionne.
8. En fin de journée, le Pilier A fusionne `develop` vers `main` uniquement si la solution compile et que tous les tests passent. **Interdits.** `git push --force`, modifier l'historique partagé, committer des fichiers `bin/`, `obj/`, des clés, des binaires de test dangereux. **Questions et blocages.** Une issue dans le dépôt, titre commençant par `[QUESTION]` ou `[BLOCAGE]`, avec le code du domaine concerné.

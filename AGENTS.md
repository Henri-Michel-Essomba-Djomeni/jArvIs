# jArvIs : instructions pour l'agent

Agent de sécurité Windows en C# (.NET 10, `net10.0-windows`), projet scolaire KEYCE, équipe de 5 piliers.
Tu travailles pour **Essomba (Pilier A)** : fondations, décision, D10 (réponse), service, intégration.
Dossier de conception : `docs/` (lire seulement le chapitre de la tâche). État du travail : `PROGRES.md`.
Réponds en français, brièvement.

## Périmètre
- Tu modifies seulement : `src/JArvIs.Core`, `src/JArvIs.Service`, `src/JArvIs.Decision`, `src/JArvIs.Response`, `tests/`.
- Interdit sans accord explicite : `Sensors` (C), `Detection` (B), `Intelligence` et `Learning` (D), `UI` (E), `tools/*`.
- Un changement d'interface ou de type dans `JArvIs.Core` (contrats) : propose-le et attends la réponse.

## Début de session
1. Lis `PROGRES.md`, puis le chapitre du dossier de la tâche en cours.
2. `git config user.name` et `git config user.email` ne doivent pas être vides, sinon arrête-toi.
3. `git fetch`, puis vérifie que les branches de la colonne « Dépend de » sont dans `origin/develop`
   (`git branch -r --merged origin/develop`). Sinon : fais la partie indépendante avec des interfaces et des faux,
   note « BLOQUÉ PAR » dans `PROGRES.md`, n'écris jamais le code d'un autre pilier à sa place.

## Git
- Branche = nom officiel du tableau 6.3 (`docs/`), créée depuis `develop` à jour. Nom absent : arrête-toi et demande.
- Jamais de commit sur `main` ou `develop`. Jamais de merge, de `push --force`, de `reset --hard`.
- **Commits fréquents** : à chaque étape cohérente ET verte (une classe ou un groupe de classes + ses tests).
  Format : `type(portée): message en français` (feat, fix, test, docs, refactor, chore).
  Jamais de commit qui ne compile pas ou dont les tests échouent.
- Identité : celle de `git config`. Pas de `--author`, pas de `Co-authored-by`, ne modifie pas `git config`.
- `git push` : seulement la branche de la tâche, après un build complet vert.
- Les PR vers `develop` sont ouvertes et fusionnées par Essomba (merge commit, pas de squash).

## Vérifier avant chaque commit
- Pendant le travail : `dotnet build src/<Projet>` puis `dotnet test --filter "FullyQualifiedName~<Zone>"`.
- Avant un push : `dotnet build` (solution entière) puis
  `dotnet test --blame-hang-timeout 15m --blame-hang-dump-type none`.
- Tout test de tube, de processus ou de réseau a `[Fact(Timeout = 60_000)]`. Un test lancé seul en filtre
  utilise `--blame-hang-timeout 90s`. Ne laisse jamais un test tourner plus de 15 minutes.

## Règles de code (dossier 8.1, zéro avertissement)
- `TreatWarningsAsErrors` est actif : nullabilité (`Nullable`), CS8602, CS8604 sont des erreurs.
- Un type public par fichier (sauf fichiers de messages IPC). Pas d'état statique modifiable.
- `async` avec `CancellationToken` partout ; `ILogger<T>` ; pas de `Console.WriteLine` dans `src/`.
- SQL toujours paramétré. Dates en ISO UTC. Textes affichés à l'utilisateur en français.
- Paquets NuGet en version 10.x (pas 11). Cible `net10.0-windows`.
- Nommage des tests : `Methode_Condition_Resultat`. Dans les tests, passe toujours un `CancellationToken` explicite.
- Tests : jamais de `netsh` réel, jamais d'écriture dans le vrai `%ProgramData%\jArvIs`
  (dossier temporaire + `EnsureCreated(applyPermissions: false)`), jamais de vrai malware (EICAR texte seulement).

## Pièges connus
- Dans un fichier sous `JArvIs.*`, le nom `Decision` désigne le namespace `JArvIs.Decision` :
  utilise `using DecisionModel = JArvIs.Core.Models.Decision;`.
- `JArvIs.Response` référence `JArvIs.Decision` (ProtectedTargets, ActionCooldown, NetworkAddress).
- Un seul verrou d'écriture SQLite par fichier (`Database`) ; ne l'imbrique pas.
- Les écritures vers un client du tube passent par `IpcBroadcaster` (délai d'envoi, tampons du tube de 64 Ko).
- Le service et les actions sensibles se testent dans un terminal **administrateur**.

## S'arrêter et demander
Spécification ambiguë, dépendance non fusionnée, fichier d'un autre pilier à modifier, changement de contrat Core,
test manuel nécessaire dans la VM.

## Fin de tâche
Mets à jour `PROGRES.md` (statut, fait, reste, commandes de vérification), commit `docs(progres): ...`,
puis résume en cinq lignes à Essomba et liste ce qu'il doit vérifier à la main dans la VM.
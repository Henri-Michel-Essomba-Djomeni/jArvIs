# 27. Garde-fous et limites

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

## 27.1 Les garde-fous

| Garde-fou | Chapitre | Comment on le vérifie |
| --- | --- | --- |
| Action automatique uniquement si réversible | 4.4, 10.4 | tests 10.8 |
| TerminateProcess jamais sans confirmation, jamais planifié | 10.4, 11.3 | tests 11.8 |
| Cibles protégées (système, jArvIs, antivirus de Windows) | 10.5 | tests 10.8 |
| Pas de répétition d'une même action pendant 10 minutes | 10.6 | tests 10.8 |
| Adresses locales jamais bloquées | 11.6 | tests 11.8 |
| Quarantaine chiffrée (AES-GCM), restauration vérifiée par SHA-256 | 11.4 | tests 11.8 |
| Date de démarrage vérifiée avant d'agir sur un processus (réutilisation de PID) | 11.5 | tests 11.8 |
| Aucune commande système assemblée en texte (ArgumentList) | 11.6 | relecture de pull request |
| Rôle administrateur vérifié pour les messages sensibles | 9.4 | tests 9.6 |
| Interrupteur par module et mode Assistance | 9.4, 26.4 | scénario S10 |
| Le modèle de langage n'écrit que du texte lu par l'humain; le modèle statistique est borné à plus ou moins 15 points | 14, 24 | tests 14.5 et 24.6 |
| Aucun contenu de fichier ni chemin complet envoyé à un service externe | 23.1, 24.4 | tests 24.6 |
| Secrets uniquement dans des variables d'environnement machine, jamais sur Git | 23.4, 24.4 | relecture de pull request,.gitignore |
| Toute action est journalisée avec sa raison | 12 | tests 12.5 |
| Un capteur ou détecteur qui plante ne fait pas tomber le service | 8.1, 9.3 | tests 9.6 |
| Aucun vrai malware, machine virtuelle avec instantané | 1, 7.2 | règle d'équipe |
| Aucun contournement d'authentification | 2.3, 25.1 | tests 25.7 |

## 27.2 Limites connues (à dire soi-même en soutenance)

- Windows uniquement; IPv4 et TCP uniquement pour D03;
- pas de pilote noyau: jArvIs observe et réagit, il n'intercepte pas avant l'exécution;
- D07 analyse après l'insertion, il ne bloque pas l'accès avant;
- le `FileSystemWatcher` ne dit pas qui écrit: l'attribution du processus (D06) est une estimation;
- les fichiers déjà chiffrés par un ransomware avant sa suspension ne sont pas restaurés;
- le corrélateur ne fusionne pas deux incidents déjà ouverts;
- D04 et D05 jugent des fichiers.eml et des adresses, ils n'interceptent ni messagerie ni navigation;
- le modèle statistique du chapitre 14 est un démonstrateur de la boucle d'amélioration;
- le journal n'est pas protégé contre la falsification (évolution possible: chaîne d'empreintes);
- D12 exige un administrateur déjà connecté et un compte local.

## 27.3 Éthique et cadre

Le projet n'est testé que sur des machines virtuelles de l'équipe, avec des fichiers de test inoffensifs. Il n'est jamais installé sur la machine d'une autre personne sans son accord éclairé. Pour les données personnelles (journaux, empreintes, adresses), l'équipe applique les règles de la loi applicable; **le texte exact à citer en soutenance est à confirmer avec l'enseignant**.

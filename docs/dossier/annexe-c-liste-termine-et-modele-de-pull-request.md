# Annexe C: Liste « Terminé » et modèle de pull request

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

Une branche est terminée quand **toutes** ces cases sont vraies:

- `dotnet build` sans erreur ni avertissement;
- `dotnet test` entièrement vert, avec les tests demandés par la fiche;
- les noms (classes, fichiers, branche, `RuleId`) sont exactement ceux du dossier;
- la section « Terminé » de la fiche est vérifiée point par point;
- aucun secret, aucun binaire, aucun dossier `bin` ou `obj` dans le commit;
- la branche est à jour avec `develop`;
- les commits suivent le format `type(domaine): description`. Modèle de description de pull request:

```text
## Objectif
(une phrase, avec le code du domaine)
## Ce qui a été fait
- ...
## Tests
- unitaires : ...
- manuel dans la VM : ...
## Liste « Terminé » (Annexe C)
- [ ] coché point par point
```

Modèle d'issue: titre `[QUESTION]` ou `[BLOCAGE]` suivi du code du domaine, puis: ce que je voulais faire, ce que j'ai lu dans le dossier (chapitre et paragraphe), ce qui ne marche pas ou manque.

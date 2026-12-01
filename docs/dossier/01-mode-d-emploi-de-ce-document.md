# 1. Mode d'emploi de ce document

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Principe fondateur.** Les membres de l'équipe n'ont pas à concevoir: ils réalisent. Toute décision est prise dans ce document. Si une information manque, ce n'est pas à l'exécutant de deviner: il ouvre une issue (voir chapitre 6) et attend la réponse.

**Structure de chaque fiche de domaine (Partie 3).** Toutes les fiches suivent le même plan, sans exception:

1. Objectif et ce que le domaine fait concrètement;
2. Entrées (quels événements il reçoit) et sorties (quels résultats il produit);
3. Fichiers et classes à créer, avec leur emplacement exact;
4. Nom de la branche Git à créer;
5. Étapes numérotées de réalisation;
6. Tests à écrire;
7. Critères « Terminé » vérifiables;
8. Pièges connus. **Règles d'or.** Une tâche = une branche = une pull request. Jamais de travail direct sur `main` ou `develop`. On ne change pas un nom de classe, de dossier ou de branche défini dans ce document sans validation écrite du responsable du dossier. Tout test avec du code « dangereux » (même simulé) se fait **uniquement dans une machine virtuelle** (chapitre 7). Aucun vrai malware n'est utilisé dans ce projet. Nous utilisons le fichier de test standard EICAR et des simulateurs inoffensifs que nous écrivons nous-mêmes. Aucune clé d'API, aucun mot de passe n'est jamais écrit dans le code ni envoyé sur Git.

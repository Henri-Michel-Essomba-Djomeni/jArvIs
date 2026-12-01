# 1. Modification du chapitre 3 (décisions techniques figées)

*Extrait de « jArvIs — Dossier v1.1 : IA locale, modèle entraîné et boucle d'apprentissage » : `jArvIs — Dossier v1.1 IA locale, modèle entraîné et boucle d'apprentissage.pdf` (PDF non versionné).*

| Sujet | Nouvelle décision | Remarque |
| --- | --- | --- |
| Explications en langage naturel | Fournisseur local Ollama (http://localhost:11434/api/chat), fournisseur en ligne optionnel, repli hors-ligne par phrases | Chaîne: Ollama, puis en ligne, puis phrases. Aucune clé pour le mode local |
| Score de risque | Règles pondérées, plus un classifieur ML.NET entraîné par l'équipe (obligatoire) | Ajustement de −15 à +15, plancher 70 si un finding Critical est sûr |
| Modèle de langage | Modèle pré-entraîné de petite taille (environ 3 milliards de paramètres), personnalisé par un Modelfile | Ce n'est pas de l'entraînement: à dire tel quel au professeur |

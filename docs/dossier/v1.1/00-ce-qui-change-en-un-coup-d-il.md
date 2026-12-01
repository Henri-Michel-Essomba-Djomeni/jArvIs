# 0. Ce qui change, en un coup d'œil

*Extrait de « jArvIs — Dossier v1.1 : IA locale, modèle entraîné et boucle d'apprentissage » : `jArvIs — Dossier v1.1 IA locale, modèle entraîné et boucle d'apprentissage.pdf` (PDF non versionné).*

| Sujet | Dossier v1.0 | Dossier v1.1 |
| --- | --- | --- |
| Explications en langage naturel | API en ligne par défaut, repli par phrases préparées | Ollama local par défaut, puis API en ligne si une clé existe, puis phrases préparées (3 niveaux) |
| Modèle ML.NET (chapitre 14) | Optionnel, Jour 6, premier sacrifié | Obligatoire, premier modèle au Jour 4, boucle d'apprentissage complète au Jour 5 |
| Données d'entraînement | 50 incidents étiquetés à la main | Jeu de données généré par nos outils (centaines d'exemples), plus les verdicts réels de l'utilisateur |
| Conseils de sécurité périodiques (« l'ami ») | Absents | Ajoutés (24.7), options activables, issus de l'audit D08 |
| Mesures montrées en soutenance | Un seul fichier de métriques | Historique des réentraînements, test sur scénario jamais vu, comparaison « règles seules » contre « règles + modèle » |

Principe inchangé: **l'IA ne décide jamais seule.** Les règles du chapitre 10 décident, le modèle nuance le score de −15 à +15, le modèle de langage explique et ne déclenche aucune action.

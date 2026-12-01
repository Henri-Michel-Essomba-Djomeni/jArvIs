# 4. Chapitre 28: planning modifié

*Extrait de « jArvIs — Dossier v1.1 : IA locale, modèle entraîné et boucle d'apprentissage » : `jArvIs — Dossier v1.1 IA locale, modèle entraîné et boucle d'apprentissage.pdf` (PDF non versionné).*

Les tâches du dossier gardent leur identifiant. Nouveautés en gras.

| Jour | Changement |
| --- | --- |
| 1 | Aucun. Pilier B vérifie en plus qu'Ollama s'installe et répond sur la machine de démonstration |
| 2 | Pilier D: début de FeatureExtractor avec le schéma provisoire |
| 3 | Schéma des caractéristiques figé en fin de journée (D valide, A signe). D11 hors-ligne livré comme prévu |
| 4 | D: modèle ML.NET et MlScoreAdjuster (T29), fournisseur Ollama (T37). B: générateur de jeu de données et jeu « or » (T36). Premier modèle entraîné sur le jeu synthétique |
| 5 | D: entraîneur complet et boucle (T30), D11 en ligne. A: intégration de l'ajustement dans le moteur de décision (T40). B: conseils de l'ami (T38). E: écran Apprentissage (T39) |
| 6 | Gel. Scénarios S1 à S12. Production des chiffres finaux (métriques, historique) |
| 7 | Répétitions de soutenance; le jeu et les mesures sont figés |

## 28.1 Jalons ajoutés

- Fin du Jour 4: premier modèle entraîné et Ollama répond à S8;
- Fin du Jour 5: S12 de bout en bout (verdict, réentraînement, score modifié, mesure affichée).

## 28.3 Nouvel ordre de sacrifice

On abandonne dans cet ordre: écran Apprentissage réduit à une sortie console, puis conseils de l'ami (24.7), puis partie en ligne de D11 et de D09, puis D05, D04, D07 réduits à leur noyau. **Jamais**: D01, D02, D03, D06, D10, la corrélation, le moteur de décision, l'interface, **le classifieur et sa mesure (chapitre 14, 14.5)**. Le chapitre 14 n'est plus sacrifiable: le professeur attend un modèle entraîné.

## 28.4 Risques ajoutés

| Id | Risque | Échéance | Repli |
| --- | --- | --- | --- |
| R10 | Ollama trop lent ou machine trop faible | Jour 4 | Modèle plus petit, Ollama sur la machine hôte, sinon mode en ligne, sinon phrases (le projet reste complet) |
| R11 | Jeu trop synthétique, résultats trop beaux | Jour 5 | Validation par scénario jamais vu, incidents réels du 14.2, formule honnête de soutenance |

# 2. Chapitre 14 (remplace entièrement la v1.0): Moteur d'apprentissage, JArvIs.Learning

*Extrait de « jArvIs — Dossier v1.1 : IA locale, modèle entraîné et boucle d'apprentissage » : `jArvIs — Dossier v1.1 IA locale, modèle entraîné et boucle d'apprentissage.pdf` (PDF non versionné).*

Pilier D (modèle, entraîneur) et Pilier B (jeu de données). Branches: `feature/learning-modele-score`, `feature/tools-modeltrainer`, `feature/learning-dataset`. Livraison: premier modèle au Jour 4, boucle complète au Jour 5. **Ce chapitre n'est plus optionnel.**

## 14.1 Principe

Un classifieur statistique estime la probabilité p qu'un incident soit une vraie menace, à partir des caractéristiques de l'incident. Il ajuste le score de risque de −15 à +15 points. Il n'a jamais le dernier mot.

Ce que nous **entraînons**: ce classifieur, avec nos propres données, nos propres outils et nos propres mesures. C'est de l'apprentissage automatique réel, à petite échelle. Ce que nous **n'entraînons pas**: le modèle de langage d'Ollama, qui est pré-entraîné et que nous personnalisons seulement (chapitre 24).

## 14.2 Les jeux de données (réponse à « faut-il des datasets?»)

Oui, il faut des données, et nous les fabriquons nous-mêmes. Règle d'or maintenue: **aucun vrai malware**. Trois sources, une quatrième qui grandit avec l'usage:

1. **Jeu synthétique par profils** (Pilier B, Jour 4). L'outil `tools/ModelTrainer --generate` produit des vecteurs de caractéristiques par profils, avec du bruit aléatoire contrôlé (graine fixe). Profils « menace »: fichier de test connu, application inconnue qui s'installe au démarrage et contacte une adresse signalée, ransomware simulé, clé USB piégée, e-mail piégé. Profils « normal »: installation d'un logiciel signé, mise à jour de navigateur, outil de développement non signé téléchargé d'Internet, sauvegarde qui modifie beaucoup de fichiers, clé USB de confiance. Les profils « normaux difficiles » sont essentiels: sans eux, le modèle apprend seulement à détecter «beaucoup de findings », et ce serait du bluff.
2. **Incidents réels des scénarios** (Pilier C et A, Jours 5 et 6). Les scénarios S1 à S7 sont rejoués 10 à 20 fois avec des variations (nom de fichier, délai, nombre de fichiers touchés) grâce à `EventInjector`. Ces incidents passent par le vrai service: ils vérifient que le jeu synthétique ressemble à la réalité.
3. **Usage normal dans la VM**: au moins deux heures avec des logiciels courants, pour récolter les vrais faux positifs.
4. **Verdicts de l'utilisateur**: chaque confirmation ou refus dans l'interface ajoute une ligne (table `feedback`, chapitre 11.7). C'est le moteur de la boucle d'apprentissage. Tailles minimales: 400 exemples au total pour le premier modèle, 100 par classe au moins, dont 20 incidents réels au minimum. Format: fichiers JSONL dans `%ProgramData%\jArvIs\data\` (`train.jsonl`, `gold.jsonl`), une ligne par exemple: { `"features": [...], "label": 1, "source": "synthetic|scenario|feedback",` `"scenario": "S3" }.` **Jeu « or » (gold).** À la première génération, 20 % des exemples sont mis de côté dans `gold.jsonl` et **ne sont jamais utilisés pour entraîner**. Ils servent à comparer toutes les versions du modèle entre elles. Public: la base publique EMBER (caractéristiques de fichiers exécutables, sans les fichiers) existe et respecte notre règle, mais son extraction demande un outillage hors du périmètre C#. **Hors périmètre**, à citer comme évolution.

## 14.3 Caractéristiques (inchangées, complétées)

Type `float`: nombre de findings par module D01 à D09 (9 valeurs), nombre de modules distincts, gravité maximale (0 pour Info à 4 pour Critical), confiance maximale, présence de `D01-HEUR-FROM-INTERNET`, présence de `D01-HEUR-UNSIGNED`, présence d'un finding D03 ou `D09-REP-BAD-IP`. **Ajouts v1.1**: présence d'une signature valide (`D01-TRUST-MS-SIGNED`), nombre de fichiers touchés par minute (D06), appareil USB de confiance (oui ou non). **Le schéma est figé à la fin du Jour 3**: tout changement après ce moment invalide les jeux déjà générés, et s'écrit à l'annexe D.

## 14.4 Fichiers

```text
JArvIs.Learning/
├─ FeatureExtractor.cs        IncidentReport -> vecteur (déterministe)
├─ ModelTrainer.cs            entraînement et évaluation (ML.NET)
├─ DatasetGenerator.cs        jeu synthétique par profils (graine fixe)
├─ MlScoreAdjuster.cs         implémente IScoreAdjuster
├─ NullScoreAdjuster.cs       renvoie 0 (modèle absent)
├─ ModelRegistry.cs           versions du modèle, historique, retour à la
version précédente
└─ ServiceRegistration.cs
tools/ModelTrainer/           console : generate, label, train, evaluate
config/learning.json          { "minExamples": 100, "minPerClass": 30,
"maxAucDrop": 0.02 }
```

L'interface `IScoreAdjuster` est celle de la v1.0 (`Adjust(incident, findings,` `currentScore)`, résultat entre −15 et +15, 0 si aucun modèle).

## 14.5 Entraînement

1. `MLContext(seed: 42)`. **Deux algorithmes sont comparés**: régression logistique (`LbfgsLogisticRegression`) et arbres (`FastTree`, paquet `Microsoft.ML.FastTree`). Le meilleur AUC sur le jeu « or » est retenu; les deux résultats sont écrits dans les métriques.
2. Séparation stratifiée 80 % / 20 % de `train.jsonl`, plus évaluation finale sur `gold.jsonl`.
3. Refus d'entraîner sous `minExamples` ou `minPerClass`: message explicite.
4. **Validation par scénario jamais vu**: pour chaque scénario S1 à S7, on entraîne sans lui et on teste sur lui. Résultat écrit dans `risk.metrics.json`. C'est la mesure honnête de la généralisation; si elle est mauvaise, on le dit.
5. Sortie: `models\risk.v<N>.zip`, `risk.metrics.json` (exactitude, précision, rappel, AUC, matrice de confusion, résultats par scénario) et une ligne ajoutée à `metrics.history.jsonl` (date, nombre d'exemples, AUC, faux positifs, faux négatifs).
6. **Remplacement du modèle actif** seulement si l'AUC sur `gold.jsonl` ne baisse pas de plus de `maxAucDrop` par rapport à la version active. Sinon: l'ancien modèle reste, le message « nouveau modèle refusé » est affiché. L'ajustement est `round((p − 0.5) ×` `30)`.
7. Intégration dans `DecisionEngine` (Pilier A, Jour 5): après le calcul du 10.3, `score =` `clamp(score + adjuster.Adjust(...), 0, 100)`, sauf qu'un incident contenant un finding Critical de confiance ≥ 0,9 ne descend jamais sous 70. L'ajustement est écrit dans `Decision.Reasoning` (par exemple « ajustement du modèle: +6 »).

## 14.6 La boucle d'apprentissage visible

1. L'utilisateur confirme ou refuse une action: une ligne `feedback` est écrite.
2. L'écran **Apprentissage** (Pilier E, Jour 5) affiche: nombre de verdicts, version du modèle actif, tableau de l'historique (AUC, faux positifs), et un bouton **Réentraîner** (administrateur). Le bouton lance `ModelTrainer train` dans un processus séparé et recharge le modèle si le 14.5.6 l'accepte.
3. Démonstration (scénario S12): un faux positif est refusé trois fois, on réentraîne, le même incident rejoué obtient un score plus bas, **mesuré et affiché**, jamais promis.

## 14.7 Tests et « Terminé »

- `FeatureExtractor` déterministe; `DatasetGenerator` produit le même fichier avec la même graine;
- `NullScoreAdjuster` renvoie 0; `MlScoreAdjuster` sans modèle renvoie 0;
- ajustement toujours entre −15 et +15; plancher 70 respecté;
- l'entraînement refuse un jeu trop petit ou déséquilibré;
- un modèle moins bon que l'actif est refusé;
- aucune ligne de `gold.jsonl` n'est présente dans `train.jsonl` (test anti-fuite);
- **Terminé** quand: un modèle est entraîné sur au moins 400 exemples dont 20 réels, `risk.metrics.json` et `metrics.history.jsonl` existent, et le scénario S12 passe deux fois de suite. **Phrase honnête pour la soutenance**: « Les données sont en grande partie synthétiques, produites par nos simulateurs. Les chiffres montrent que la boucle fonctionne; la validation par scénario jamais vu donne l'estimation la plus réaliste de la généralisation.»

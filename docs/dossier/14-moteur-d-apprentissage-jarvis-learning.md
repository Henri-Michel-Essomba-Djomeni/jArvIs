# 14. Moteur d'apprentissage: JArvIs.Learning

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier D.** Branche: `feature/learning-modele-score`. Livraison: Jour 6, **version 2 optionnelle**. Le reste du projet ne dépend pas de ce chapitre; s'il n'est pas livré, il devient une diapositive « évolutions » de la soutenance.

## 14.1 Principe

Un petit modèle statistique ajuste le score de risque de **−15 à +15 points**, à partir des verdicts que l'utilisateur donne dans l'interface (table `feedback`, chapitre 11.7). Il n'a **jamais** le dernier mot: les règles du chapitre 10 décident, le modèle nuance. Honnêteté obligatoire: avec quelques dizaines d'exemples, c'est un **démonstrateur de la boucle d'amélioration**, pas un modèle de production.

## 14.2 Données

- Une ligne d'entraînement par incident ayant un verdict `confirmed_threat` (vrai) ou `false_positive` (faux) dans `feedback`;
- **caractéristiques** (type `float`): nombre de findings par module `D01` à `D09` (9 valeurs), nombre de modules distincts, gravité maximale (0 pour `Info` à 4 pour `Critical`), confiance maximale, présence de `D01-HEUR-FROM-INTERNET`, présence de `D01-HEUR-UNSIGNED`, présence d'un finding `D03` ou `D09-REP-BAD-IP`;
- jeu d'entraînement: les incidents des scénarios S1 à S7 (menaces) et d'au moins une heure d'usage normal dans la VM avec des logiciels courants (faux positifs éventuels).
- L'étiquetage se fait par la commande:

```text
dotnet run --project tools/ModelTrainer -- label --incident <guid> --verdict
confirmed_threat
```

## 14.3 Fichiers

```text
JArvIs.Learning/
├─ FeatureExtractor.cs       IncidentReport -> vecteur de caractéristiques
├─ ModelTrainer.cs           entraînement et évaluation (ML.NET)
├─ MlScoreAdjuster.cs        implémente IScoreAdjuster
├─ NullScoreAdjuster.cs      renvoie 0 (modèle absent)
└─ ServiceRegistration.cs
tools/ModelTrainer/          console : label, train
JArvIs.Core/Contracts/IScoreAdjuster.cs   (nouveau fichier ajouté par le
Pilier D)
public interface IScoreAdjuster
{
    // Ajustement entre -15 et +15, ou 0 si aucun modèle n'est disponible.
    int Adjust(Incident incident, IReadOnlyList<Finding> findings, int
currentScore);
}
```

Paquet: `dotnet add src/JArvIs.Learning package Microsoft.ML`. Création de l'outil: `dotnet new console -n ModelTrainer -o tools/ModelTrainer`, puis `dotnet sln add` `tools/ModelTrainer.`

## 14.4 Entraînement et usage

1. `MLContext(seed: 42)`, algorithme `mlContext.BinaryClassification.Trainers.LbfgsLogisticRegression`, séparation 80 % / 20 % (`TrainTestSplit`).
2. **Refus d'entraîner** s'il y a moins de 50 incidents étiquetés ou moins de 10 de chaque classe: message explicite.
3. Sortie: `%ProgramData%\jArvIs\config\models\risk.zip` et un fichier `risk.metrics.json` (exactitude, précision, rappel, AUC mesurés sur les 20 % de test). **Ces chiffres sont ceux montrés en soutenance, tels que mesurés.**
4. `MlScoreAdjuster` charge le modèle au démarrage. Avec la probabilité `p` de menace: `ajustement = round((p − 0.5) × 30)`, donc entre −15 et +15.
5. **Intégration (Pilier A, Jour 6, seulement si le modèle est livré)**: dans `DecisionEngine`, après le calcul du 10.3, `score = clamp(score + adjuster.Adjust(...), 0, 100)`, **sauf** qu'un incident contenant un finding `Critical` de confiance ≥ 0,9 ne descend jamais sous 70. L'ajustement est ajouté à `Decision.Reasoning` (par exemple «ajustement du modèle: +6 »).

## 14.5 Tests et « Terminé »

- extraction des caractéristiques déterministe (mêmes findings, même vecteur);
- `NullScoreAdjuster` renvoie 0; `MlScoreAdjuster` sans fichier modèle renvoie 0;
- l'ajustement reste entre −15 et +15 pour n'importe quelle probabilité;
- le plancher 70 du finding `Critical` est respecté;
- l'entraînement refuse un jeu de 49 incidents;
- **Terminé** quand un modèle est entraîné sur au moins 50 incidents étiquetés et que `risk.metrics.json` existe. Sinon: chapitre déclaré « non livré » dans la soutenance.

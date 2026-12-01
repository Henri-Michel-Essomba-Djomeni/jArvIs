# 10. Moteur de décision et score de risque: JArvIs.Decision

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

**Pilier A.** Branche: `feature/decision-score-risque`. Livraison: Jour 2.

## 10.1 Principe

Le score est calculé par des **règles déterministes**, pas par un modèle opaque. Pour une soutenance, c'est un avantage: chaque point du score s'explique. Le modèle ML.NET du chapitre 14 pourra l'ajuster en V2, sans jamais lui retirer le dernier mot.

## 10.2 Fichiers

```text
JArvIs.Decision/
├─ DecisionEngine.cs              implémente IDecisionEngine
├─ Scoring/RiskScorer.cs          calcul du score
├─ Scoring/ScoringWeights.cs      poids et listes de confiance
├─ Planning/ActionPlanner.cs      choix des actions
├─ Safety/ProtectedTargets.cs     liste de protection absolue
├─ Safety/ActionCooldown.cs       anti-répétition
├─ Config/AutonomyConfigProvider.cs   lecture de config/autonomy.json
└─ ServiceRegistration.cs
```

## 10.3 Algorithme du score (définitif)

1. **Points de chaque finding de risque**: `points = base(gravité) × confiance`, avec base: Info 5, Low 15, Medium 35, High 60, Critical 85.
2. **Combinaison** (« OU probabiliste », le score ne dépasse jamais 100):

```text
combined = 100 \times \left(1 - \prod_i \left(1 - \frac{points_i}
{100}\right)\right)
```

3. **Bonus de corrélation**: on regarde le module de chaque finding (le préfixe du `RuleId`, par exemple `D01` dans `D01-YARA-EICAR`). Bonus = +10 par module distinct au-delà du premier, plafonné à +30.
4. **Règles de confiance**: certains findings ne sont pas des risques mais des preuves de confiance. Ils sont exclus des points de risque et **soustraient** au score:

| RuleId | Effet |
| --- | --- |
| D01-TRUST-KNOWN-GOOD-HASH | score forcé à 0 (hash dans la liste blanche) |
| D01-TRUST-MS-SIGNED | −30 |
| D09-REP-CLEAN | −20 |

5. **Résultat**: `score = clamp(round(combined + bonus − confiance), 0, 100)`, arrondi au plus proche (0,5 vers le haut). **Exemples de référence (servent de tests):**

| Cas | Calcul | Score |
| --- | --- | --- |
| A: un finding High, confiance 0,9 | 60 × 0,9 = 54 | 54 |
| B: un finding Critical, confiance 1,0 | 85 | 85 |
| C: Medium 0,8 (28) + High 0,7 (42) + Medium 0,6 (21), trois modules distincts | 100 × (1 − 0,72 × 0,58 × 0,79) = 67,01; bonus +20 | 87 |
| D: un finding Medium confiance 0,5 (17,5) + D01-TRUST-MS-SIGNED | 17,5 − 30 → plancher | 0 |
| E: n'importe quels findings + D01-TRUST-KNOWN-GOOD-HASH | forcé | 0 |
| F: aucun finding |   | 0 |

## 10.4 Planification des actions

| Score | Decision.Actions | RequiresUserConfirmation |
| --- | --- | --- |
| 0 à ObserveBelow − 1 (0 à 39) | Observe | non |
| ObserveBelow à AutoActFrom − 1 (40 à 69) | AskUser suivi des actions proposées | oui |
| AutoActFrom à 100 (70 à 100) et AllowAutoActions | actions réversibles seulement | non |
| 70 et plus mais AllowAutoActions faux | comme la tranche 40 à 69 | oui |

Actions réversibles choisies, dans cet ordre: `SuspendProcess` (si l'incident a un processus), `BlockConnection` (si des connexions sortantes publiques sont liées à l'incident), `QuarantineFile` (si l'incident a un fichier). **`TerminateProcess` n'est jamais planifiée par le moteur**: seul un utilisateur peut la demander depuis l'interface.

Une cible protégée (10.5) ne reçoit jamais d'action: la décision est alors `AskUser` quel que soit le score.

`Decision.Reasoning` contient une phrase technique courte, par exemple: `Score 87: 3` `modules concordants (D01, D02, D03); fichier non signé; connexion vers une` `IP signalée.` L'assistant D11 la reformule ensuite pour l'utilisateur.

## 10.5 Protection absolue (`ProtectedTargets`)

- **Fichiers protégés**: tout chemin sous le dossier Windows (`%WINDIR%`), **sauf** `%WINDIR%\Temp`; les dossiers d'installation et de données de jArvIs.
- **Processus protégés**: PID 0 et 4; et les noms `System`, `Registry`, `smss`, `csrss`, `wininit`, `winlogon`, `services`, `lsass`, `svchost`, `dwm`, `explorer`, `fontdrvhost`, `MsMpEng`, `SecurityHealthService`, `JArvIs.Service`, `JArvIs.UI`.
- **Piège évité volontairement**: un processus n'est protégé que si son nom et son emplacement correspondent (le dossier `System32` ou `SysWOW64`). Un malware qui s'appelle `svchost.exe` mais tourne depuis `Downloads` n'est donc **pas** protégé.

## 10.6 Anti-répétition

`ActionCooldown` empêche de répéter la même action sur la même cible pendant 10 minutes. Cela évite les boucles quand un fichier est restauré puis rescanné.

## 10.7 Configuration

`config/autonomy.json`, créé avec ces valeurs si absent: `{ "observeBelow": 40,` `"autoActFrom": 70, "allowAutoActions": true }`. `AutonomyConfigProvider` relit le fichier si sa date de modification a changé. Validation: `0 < observeBelow < autoActFrom` `<= 100`; sinon on garde les valeurs par défaut et on journalise l'erreur.

## 10.8 Étapes, tests, « Terminé »

1. Branche `feature/decision-score-risque`, paquets: aucun de plus.
2. Écrire `ScoringWeights`, puis `RiskScorer`, puis `ProtectedTargets`, `ActionCooldown`, `ActionPlanner`, `AutonomyConfigProvider`, enfin `DecisionEngine` qui assemble le tout.
3. Enregistrer les classes dans `ServiceRegistration.cs`.
4. Tests obligatoires: les six cas A à F du 10.3 avec les scores exacts; la bascule de tranche à 39/40 et à 69/70; une cible protégée donne `AskUser`; un `svchost.exe` hors `System32` n'est pas protégé; le cooldown bloque la deuxième action dans les 10 minutes.
5. **Terminé** quand tous ces tests passent et que `DecisionWorker` utilise le moteur de bout en bout avec un faux finding.

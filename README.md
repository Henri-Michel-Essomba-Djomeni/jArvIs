# jArvIs

Agent de sécurité local : règles pondérées + classifieur ML.NET + explications Ollama.
L'IA ne décide jamais seule.

## Structure
- src/JArvIs.Core : contrats, bus d'événements, journal SQLite
- src/JArvIs.Learning : modèle de score (ML.NET)
- src/JArvIs.Service : service Windows
- src/JArvIs.UI : interface WPF
- tools/ModelTrainer : generate, label, train, evaluate
- tests/ : tests xUnit

## Règles Git
Une branche par tâche (voir suivi), pull request obligatoire, pas de commit direct sur main.
# Annexe B: Fichiers de configuration et variables

*Extrait de « jArvIs — Dossier de conception et de réalisation » : `jArvIs — Dossier de conception et de réalisation.pdf` (PDF non versionné).*

Tous les fichiers de configuration sont dans `%ProgramData%\jArvIs\config\` et créés avec leurs valeurs par défaut s'ils manquent.

| Fichier ou variable | Contenu | Chapitre |
| --- | --- | --- |
| autonomy.json | { "observeBelow": 40, "autoActFrom": 70, "allowAutoActions": true } | 10.7 |
| modules.json | { "D01": true, "D02": true,... "D12": true }; un code absent vaut activé | 9.3, 13.5 |
| intel.json | quota et activation du service de réputation | 23.2 |
| llm.json | point d'accès, modèle, délai, taille de réponse | 24.2 |
| recovery.json | PIN minimal, essais, verrouillage, tolérance TOTP | 25.2 |
| baseline-ports.json | ports en écoute au premier démarrage | 17.4 |
| trusted-devices.json | numéros de série USB de confiance | 21.4 |
| JARVIS_VT_KEY (variable machine) | clé du service de réputation | 23.4 |
| JARVIS_LLM_KEY (variable machine) | clé du modèle de langage | 24.4 |

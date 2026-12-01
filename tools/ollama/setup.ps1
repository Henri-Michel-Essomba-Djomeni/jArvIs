# jArvIs : installe le modèle de base puis crée « jarvis-assistant » à partir du Modelfile (dossier v1.1, 24.4 bis).
# Prérequis : Ollama installé et lancé. Aucune clé n'est nécessaire.
$ErrorActionPreference = 'Stop'
$modelfile = Join-Path $PSScriptRoot 'Modelfile'

# Le modèle de base est lu dans le Modelfile : un seul endroit à modifier.
$base = (Select-String -Path $modelfile -Pattern '^FROM\s+(.+)$').Matches[0].Groups[1].Value.Trim()

Write-Host "Téléchargement du modèle de base : $base"
ollama pull $base

Write-Host 'Création de jarvis-assistant'
ollama create jarvis-assistant -f $modelfile

ollama list
Write-Host 'Test rapide (la première réponse peut prendre du temps) :'
ollama run jarvis-assistant 'Réponds en une phrase : que fais-tu ?'

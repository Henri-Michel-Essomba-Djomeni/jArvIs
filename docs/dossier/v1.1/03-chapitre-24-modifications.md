# 3. Chapitre 24: modifications

*Extrait de « jArvIs — Dossier v1.1 : IA locale, modèle entraîné et boucle d'apprentissage » : `jArvIs — Dossier v1.1 IA locale, modèle entraîné et boucle d'apprentissage.pdf` (PDF non versionné).*

## 24.2 (remplace le bloc `config/llm.json`)

```text
config/llm.json
{ "provider": "ollama", "enabled": true,
  "endpoint": "http://localhost:11434/api/chat",
  "model": "jarvis-assistant", "timeoutSeconds": 30,
  "warmupTimeoutSeconds": 90, "maxTokens": 400,
  "online": { "enabled": false,
              "endpoint": "https://api.anthropic.com/v1/messages",
              "model": "claude-haiku-5-5", "timeoutSeconds": 10 } }
```

Nouveau fichier: `OllamaProvider.cs`. `LlmClient` devient un orchestrateur de fournisseurs.

## 24.4 bis Mode local (Ollama), par défaut

- Installation: Ollama installé sur la machine (ou dans la VM). Modèle de base d'environ 3 milliards de paramètres, **choisi et figé au Jour 4** après un test de vitesse sur la VM (`ollama pull <modèle>`). Prévoir 8 Go de mémoire pour la VM; sinon voir le risque R10.
- Personnalisation (ce n'est pas de l'entraînement): un fichier `tools/ollama/Modelfile` contient `FROM <modèle>`, `PARAMETER temperature 0.2`, `PARAMETER num_ctx 4096` et `SYSTEM` avec le message système du 24.4. Création:

```text
ollama create jarvis-assistant -f tools/ollama/Modelfile .
```

- Requête:

```text
var body = new
{
    model = config.Model,
    stream = false,
    keep_alive = "30m",
    messages = new object[]
    {
        new { role = "system", content = SystemPrompt },
        new { role = "user", content = prompt }
    },
    options = new { num_predict = config.MaxTokens, temperature = 0.2 }
};
using var request = new HttpRequestMessage(HttpMethod.Post, config.Endpoint)
{ Content = JsonContent.Create(body) };
using var response = await http.SendAsync(request, timeoutToken);
response.EnsureSuccessStatusCode();
using var json = await JsonDocument.ParseAsync(
    await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
string text = json.RootElement.GetProperty("message")
    .GetProperty("content").GetString() ?? "";
```

- **Garde-fou réseau**: pour le fournisseur local, l'adresse doit être une boucle locale (`localhost`, `127.0.0.1`) ou une adresse privée (réseau hôte de la VM). Toute adresse publique est refusée au démarrage. C'est le même principe que « aucune donnée ne sort de la machine ».
- **Préchauffage**: au démarrage du service, une requête vide charge le modèle en mémoire (délai `warmupTimeoutSeconds`). Ensuite, le délai normal s'applique. Sans cela, la première réponse dépasserait le délai et déclencherait le repli.
- Le `Redactor` et le bloc de données (injection de prompt) restent **identiques**: un modèle local est aussi manipulable par un nom de fichier piégé.
- Ordre de repli: Ollama, puis en ligne (si `online.enabled` et clé présente), puis `TemplateExplainer`. Aucun message d'erreur pour l'utilisateur; l'interface indique seulement la source (« local », « en ligne », « hors-ligne »).

## 24.7 Les conseils de l'ami (nouveau)

D11 joue aussi le rôle d'un ami qui donne un conseil de sécurité de temps en temps. Un conseil est une **suggestion lue**, jamais une action.

- `AdviceService` (worker du service) choisit un conseil toutes les `frequencyHours` heures et au lancement de l'interface: d'abord un contrôle D08 en échec non encore conseillé, puis un conseil d'habitude issu de `rules/advice.fr.json` (mises à jour, mots de passe, sauvegardes).
- Reformulation « amicale » par le fournisseur actif, avec repli sur la phrase du fichier.
- Même `Redactor`, même bloc de données.
- Options activables (`config/advice.json`): `{ "enabled": true,` `"frequencyHours": 24, "categories": { "audit": true, "habits": true },` `"quietHours": ["22:00", "07:00"] }`. Écran Paramètres: un interrupteur par catégorie et la fréquence.
- Table `advice_log` (migration `002_advice.sql`, Pilier A): identifiant du conseil, date d'affichage, ignoré ou lu. Un conseil ignoré n'est pas répété avant 7 jours.
- **Terminé**: scénario S11.

## 24.6 (complété)

Tests ajoutés: `OllamaProvider` avec un faux `HttpMessageHandler` (réponse lue, erreur 500, délai dépassé); adresse publique refusée; ordre de repli respecté; `AdviceService` ne répète pas un conseil ignoré et respecte les heures calmes. Le scénario S8 devient: réponse en mode **hors-ligne, local et en ligne** (le mode en ligne seulement si une clé existe).

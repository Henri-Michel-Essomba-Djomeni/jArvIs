namespace JArvIs.Intelligence.Explanation;

/// <summary>Contenu de config/llm.json (format du dossier v1.1, 24.2). Le nom du modèle se change sans recompiler.</summary>
public sealed record LlmConfig(
    bool Enabled = true,
    string Provider = "ollama",
    string Endpoint = "http://localhost:11434/api/chat",
    string Model = "jarvis-assistant",
    int TimeoutSeconds = 30,
    int WarmupTimeoutSeconds = 90,
    int MaxTokens = 400,
    OnlineLlmConfig? Online = null)
{
    public OnlineLlmConfig OnlineOrDefault => Online ?? new OnlineLlmConfig();
}

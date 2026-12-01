namespace JArvIs.Intelligence.Explanation;

/// <summary>Partie « en ligne » de config/llm.json (désactivée par défaut).</summary>
public sealed record OnlineLlmConfig(
    bool Enabled = false,
    string Endpoint = "https://api.anthropic.com/v1/messages",
    string Model = "claude-haiku-5-5",
    int TimeoutSeconds = 10);

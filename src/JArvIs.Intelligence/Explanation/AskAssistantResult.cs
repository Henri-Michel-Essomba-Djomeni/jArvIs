namespace JArvIs.Intelligence.Explanation;

/// <summary>Réponse de AskAssistant : { answer, onlineAvailable } (Annexe F) plus la source affichée par l'interface.</summary>
internal sealed record AskAssistantResult(string Answer, bool OnlineAvailable, string Source);

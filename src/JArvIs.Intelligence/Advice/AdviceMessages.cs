namespace JArvIs.Intelligence.Advice;

/// <summary>
/// Noms des messages IPC du module Conseils (D11).
/// PROPOSITION à valider avec Essomba (Pilier A) et le Pilier E (interface).
/// Isolés ici pour permettre un renommage immédiat sans impact sur Core.
/// </summary>
public static class AdviceMessages
{
    public const string GetAdvice = "GetAdvice";
    public const string MarkAdvice = "MarkAdvice";

    internal sealed record CommandResult(bool Ok, string? Error = null);
}

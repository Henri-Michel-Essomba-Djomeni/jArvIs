namespace JArvIs.Response;

/// <summary>Résultat d'un gestionnaire. UndoDataJson non nul signifie « réversible ».</summary>
public sealed record HandlerResult(bool Success, string Message, string? UndoDataJson)
{
    public static HandlerResult Done(string message, string? undoDataJson) => new(true, message, undoDataJson);

    public static HandlerResult Failed(string message) => new(false, message, null);
}
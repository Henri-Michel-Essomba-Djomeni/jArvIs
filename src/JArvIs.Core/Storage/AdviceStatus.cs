namespace JArvIs.Core.Storage;

public static class AdviceStatus
{
    public const string Shown = "shown";
    public const string Read = "read";
    public const string Ignored = "ignored";

    private static readonly string[] All = { Shown, Read, Ignored };

    public static void EnsureValid(string status)
    {
        if (!All.Contains(status))
            throw new ArgumentException($"Statut de conseil inconnu : {status}", nameof(status));
    }
}
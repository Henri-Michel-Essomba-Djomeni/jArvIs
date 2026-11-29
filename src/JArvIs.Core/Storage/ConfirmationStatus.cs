namespace JArvIs.Core.Storage;

public static class ConfirmationStatus
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Refused = "refused";

    private static readonly string[] All = { Pending, Approved, Refused };

    public static void EnsureValid(string status)
    {
        if (!All.Contains(status))
            throw new ArgumentException($"Statut de confirmation inconnu : {status}", nameof(status));
    }
}
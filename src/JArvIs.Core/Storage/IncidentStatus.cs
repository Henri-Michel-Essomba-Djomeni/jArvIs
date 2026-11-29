namespace JArvIs.Core.Storage;

public static class IncidentStatus
{
    public const string Open = "open";
    public const string Pending = "pending";
    public const string Contained = "contained";
    public const string Dismissed = "dismissed";
    public const string Closed = "closed";

    private static readonly string[] All = { Open, Pending, Contained, Dismissed, Closed };

    /// <summary>Un incident rejeté ou clos reçoit une date de clôture (base de la purge à 90 jours).</summary>
    public static bool IsClosed(string status) => status is Dismissed or Closed;

    public static void EnsureValid(string status)
    {
        if (!All.Contains(status))
            throw new ArgumentException($"Statut d'incident inconnu : {status}", nameof(status));
    }
}
namespace JArvIs.Response.Quarantine;

public sealed record RestoreResult(bool Success, string Message, string? RestoredPath, string? Sha256)
{
    public static RestoreResult Failed(string message) => new(false, message, null, null);
}
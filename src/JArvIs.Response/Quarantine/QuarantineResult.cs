namespace JArvIs.Response.Quarantine;

public sealed record QuarantineResult(bool Success, string Message, Guid? QuarantineId, string? Sha256)
{
    public static QuarantineResult Failed(string message) => new(false, message, null, null);
}
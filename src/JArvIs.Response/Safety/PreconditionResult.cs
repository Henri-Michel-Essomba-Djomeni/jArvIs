namespace JArvIs.Response.Safety;

public sealed record PreconditionResult(bool Allowed, string? Reason)
{
    public static PreconditionResult Ok { get; } = new(true, null);

    public static PreconditionResult Denied(string reason) => new(false, reason);
}
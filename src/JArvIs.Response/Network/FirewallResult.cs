namespace JArvIs.Response.Network;

public sealed record FirewallResult(bool Success, string Message)
{
    public static FirewallResult Ok(string message) => new(true, message);

    public static FirewallResult Failed(string message) => new(false, message);
}
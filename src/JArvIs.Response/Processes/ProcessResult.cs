namespace JArvIs.Response.Processes;

public sealed record ProcessResult(bool Success, string Message)
{
    public static ProcessResult Ok(string message) => new(true, message);

    public static ProcessResult Failed(string message) => new(false, message);
}
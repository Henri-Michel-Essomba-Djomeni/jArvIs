namespace JArvIs.Response.Quarantine;

public sealed class QuarantineCorruptedException : Exception
{
    public QuarantineCorruptedException(string message, Exception? inner = null) : base(message, inner) { }
}
namespace JArvIs.Core.Storage;

internal static class Sha256Format
{
    /// <summary>Minuscules, sans espaces ; refuse tout ce qui n'est pas 64 caractères hexadécimaux.</summary>
    public static string Normalize(string sha256)
    {
        var value = sha256.Trim().ToLowerInvariant();
        if (value.Length != 64 || !value.All(Uri.IsHexDigit))
            throw new ArgumentException("SHA-256 invalide : 64 caractères hexadécimaux attendus.", nameof(sha256));
        return value;
    }
}
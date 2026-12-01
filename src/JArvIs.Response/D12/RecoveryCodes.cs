using System.Security.Cryptography;

namespace JArvIs.Response.D12;

/// <summary>Codes de secours : 10 codes XXXX-XXXX-XXXX, stockés seulement sous forme d'empreintes salées.</summary>
public static class RecoveryCodes
{
    public const int Count = 10;
    public const int HashIterations = 100_000;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int Length = 12;

    public static string Generate()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return Format(chars);
    }

    /// <summary>Des codes tous différents.</summary>
    public static IReadOnlyList<string> GenerateSet(int count = Count)
    {
        var codes = new HashSet<string>();
        while (codes.Count < count) codes.Add(Generate());
        return codes.ToList();
    }

    /// <summary>Met en majuscules et accepte avec ou sans tirets ou espaces. Renvoie null si le code est mal formé.</summary>
    public static string? Normalize(string? input)
    {
        if (input is null) return null;
        var clean = new string(input.Where(c => c != '-' && !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        if (clean.Length != Length || clean.Any(c => !Alphabet.Contains(c))) return null;
        return Format(clean);
    }

    /// <param name="iterations">100 000 en production ; les tests peuvent le réduire pour aller plus vite.</param>
    public static (byte[] Hash, byte[] Salt) Hash(string code, int iterations = HashIterations) =>
        PinHasher.Hash(Normalize(code) ?? throw new ArgumentException("Code de secours mal formé.", nameof(code)), iterations);

    public static bool Verify(string? code, byte[] hash, byte[] salt, int iterations = HashIterations)
    {
        var normalized = Normalize(code);
        return normalized is not null && PinHasher.Verify(normalized, hash, salt, iterations);
    }

    private static string Format(ReadOnlySpan<char> chars) =>
        $"{chars[..4]}-{chars[4..8]}-{chars[8..12]}";
}
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace JArvIs.Response.D12;

/// <summary>Code à usage unique, RFC 6238 : HMAC-SHA1, 6 chiffres, pas de 30 secondes.</summary>
public static class Totp
{
    public const int Digits = 6;
    public const int PeriodSeconds = 30;

    public static string Compute(byte[] key, long counter)
    {
        Span<byte> message = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(message, counter);

        var hash = HMACSHA1.HashData(key, message);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16)
                   | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>Compteur = secondes Unix / 30.</summary>
    public static long CounterAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / PeriodSeconds;

    /// <summary>Accepte le pas courant plus ou moins <paramref name="toleranceSteps"/>. Comparaison en temps constant.</summary>
    public static bool Verify(byte[] key, string? code, DateTimeOffset now, int toleranceSteps)
    {
        if (code is null || code.Length != Digits || !code.All(char.IsAsciiDigit)) return false;

        var given = Encoding.ASCII.GetBytes(code);
        var counter = CounterAt(now);
        var accepted = false;

        // On parcourt tous les pas, sans s'arrêter au premier trouvé.
        for (var step = -toleranceSteps; step <= toleranceSteps; step++)
        {
            var expected = Encoding.ASCII.GetBytes(Compute(key, counter + step));
            accepted |= CryptographicOperations.FixedTimeEquals(expected, given);
        }
        return accepted;
    }
}
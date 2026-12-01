using System.Security.Cryptography;

namespace JArvIs.Response.D12;

/// <summary>Empreinte PBKDF2-SHA256 salée, comparée en temps constant (25.3).</summary>
public static class PinHasher
{
    public const int SaltSize = 16;
    public const int HashSize = 32;
    public const int PinIterations = 600_000;

    public static (byte[] Hash, byte[] Salt) Hash(string secret, int iterations = PinIterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        return (Compute(secret, salt, iterations), salt);
    }

    public static byte[] Compute(string secret, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, HashSize);

    public static bool Verify(string secret, byte[] expectedHash, byte[] salt, int iterations = PinIterations) =>
        CryptographicOperations.FixedTimeEquals(Compute(secret, salt, iterations), expectedHash);
}
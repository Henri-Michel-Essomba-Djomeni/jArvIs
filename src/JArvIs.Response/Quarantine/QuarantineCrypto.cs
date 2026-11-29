using System.Security.Cryptography;

namespace JArvIs.Response.Quarantine;

/// <summary>Format .jqr : « JQR1 » (4 octets) + nonce (12) + tag (16) + contenu chiffré, AES-GCM 256 bits (11.4).</summary>
public static class QuarantineCrypto
{
    private const int MagicSize = 4;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = MagicSize + NonceSize + TagSize;

    private static ReadOnlySpan<byte> Magic => "JQR1"u8;

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, byte[] key)
    {
        var output = new byte[HeaderSize + plaintext.Length];
        Magic.CopyTo(output);

        var nonce = output.AsSpan(MagicSize, NonceSize);
        var tag = output.AsSpan(MagicSize + NonceSize, TagSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, output.AsSpan(HeaderSize), tag);
        return output;
    }

    /// <summary>Lève QuarantineCorruptedException si l'en-tête est invalide ou si le tag GCM ne correspond pas.</summary>
    public static byte[] Decrypt(ReadOnlySpan<byte> file, byte[] key)
    {
        if (file.Length < HeaderSize || !file[..MagicSize].SequenceEqual(Magic))
            throw new QuarantineCorruptedException("en-tête de quarantaine invalide");

        var nonce = file.Slice(MagicSize, NonceSize);
        var tag = file.Slice(MagicSize + NonceSize, TagSize);
        var cipher = file[HeaderSize..];
        var plaintext = new byte[cipher.Length];

        using var aes = new AesGcm(key, TagSize);
        try
        {
            aes.Decrypt(nonce, cipher, tag, plaintext);
        }
        catch (CryptographicException ex)
        {
            throw new QuarantineCorruptedException("le contrôle d'intégrité AES-GCM a échoué", ex);
        }
        return plaintext;
    }
}
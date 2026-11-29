using System.Security.Cryptography;
using JArvIs.Response.Quarantine;

namespace JArvIs.Tests.Response;

public class QuarantineCryptoTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    private static readonly byte[] Content = "contenu de test à chiffrer"u8.ToArray();

    [Fact]
    public void EncryptThenDecrypt_ReturnsTheOriginalContent()
    {
        var encrypted = QuarantineCrypto.Encrypt(Content, Key);

        Assert.Equal(Content, QuarantineCrypto.Decrypt(encrypted, Key));
        Assert.Equal("JQR1"u8.ToArray(), encrypted[..4]);
        Assert.Equal(4 + 12 + 16 + Content.Length, encrypted.Length);
    }

    [Fact]
    public void TwoEncryptionsOfTheSameContent_Differ()
    {
        Assert.NotEqual(QuarantineCrypto.Encrypt(Content, Key), QuarantineCrypto.Encrypt(Content, Key));
    }

    [Theory]
    [InlineData(1)]    // en-tête
    [InlineData(6)]    // nonce
    [InlineData(20)]   // tag
    [InlineData(40)]   // contenu chiffré
    public void AlteredFile_IsRejected(int offset)
    {
        var encrypted = QuarantineCrypto.Encrypt(Content, Key);
        encrypted[offset] ^= 0xFF;

        Assert.Throws<QuarantineCorruptedException>(() => QuarantineCrypto.Decrypt(encrypted, Key));
    }

    [Fact]
    public void WrongKey_IsRejected()
    {
        var encrypted = QuarantineCrypto.Encrypt(Content, Key);

        Assert.Throws<QuarantineCorruptedException>(() =>
            QuarantineCrypto.Decrypt(encrypted, RandomNumberGenerator.GetBytes(32)));
    }

    [Fact]
    public void TooShortFile_IsRejected() =>
        Assert.Throws<QuarantineCorruptedException>(() => QuarantineCrypto.Decrypt(new byte[10], Key));
}
using JArvIs.Detection.D01.Trust;

namespace JArvIs.Tests.Detection.D01;

public sealed class MotwReaderTests : IDisposable
{
    private readonly string _tempDir;
    private readonly MotwReader _reader = new();

    public MotwReaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_motw_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void IsFromInternet_WithZoneId3_ReturnsTrue()
    {
        var file = Path.Combine(_tempDir, "download.exe");
        File.WriteAllBytes(file, [0x4D, 0x5A]); // contenu bidon

        // Écrire le flux alternatif Zone.Identifier
        File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");

        Assert.True(_reader.IsFromInternet(file));
    }

    [Fact]
    public void IsFromInternet_WithZoneId2_ReturnsFalse()
    {
        var file = Path.Combine(_tempDir, "local.exe");
        File.WriteAllBytes(file, [0x4D, 0x5A]);

        File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=2\r\n");

        Assert.False(_reader.IsFromInternet(file));
    }

    [Fact]
    public void IsFromInternet_WithoutZoneIdentifier_ReturnsFalse()
    {
        var file = Path.Combine(_tempDir, "nozone.exe");
        File.WriteAllBytes(file, [0x4D, 0x5A]);

        // Pas de flux :Zone.Identifier
        Assert.False(_reader.IsFromInternet(file));
    }

    [Fact]
    public void IsFromInternet_NonexistentFile_ReturnsFalse_NoException()
    {
        Assert.False(_reader.IsFromInternet(Path.Combine(_tempDir, "doesnotexist.exe")));
    }

    [Fact]
    public void IsFromInternet_NullPath_ReturnsFalse()
    {
        Assert.False(_reader.IsFromInternet(null!));
    }

    [Fact]
    public void ContainsZoneId3_CaseInsensitive_Works()
    {
        Assert.True(MotwReader.ContainsZoneId3("[ZoneTransfer]\r\nZONEID=3\r\n"));
        Assert.True(MotwReader.ContainsZoneId3("[ZoneTransfer]\r\nzoneid=3\r\n"));
    }

    [Fact]
    public void ContainsZoneId3_WithSpaces_Works()
    {
        Assert.True(MotwReader.ContainsZoneId3("[ZoneTransfer]\r\n  ZoneId = 3  \r\n"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { /* nettoyage best-effort */ }
    }
}

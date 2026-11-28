using JArvIs.Core.Paths;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class InMemoryWhitelistTests : IDisposable
{
    private readonly string _tempDir;

    public InMemoryWhitelistTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_wl_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        Directory.CreateDirectory(Path.Combine(_tempDir, "rules"));
    }

    [Fact]
    public void Contains_ReturnsTrue_ForKnownHash_CaseInsensitive()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, "rules", "known_good_hashes.txt"),
            "abcdef1234567890abcdef1234567890abcdef1234567890abcdef1234567890;MonApp\n");

        var paths = new JArvIsPaths(_tempDir);
        var whitelist = new InMemoryWhitelist(paths, NullLogger<InMemoryWhitelist>.Instance);

        Assert.True(whitelist.Contains("ABCDEF1234567890ABCDEF1234567890ABCDEF1234567890ABCDEF1234567890"));
    }

    [Fact]
    public void Contains_ReturnsFalse_ForUnknownHash()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, "rules", "known_good_hashes.txt"),
            "abcdef1234567890abcdef1234567890abcdef1234567890abcdef1234567890;MonApp\n");

        var paths = new JArvIsPaths(_tempDir);
        var whitelist = new InMemoryWhitelist(paths, NullLogger<InMemoryWhitelist>.Instance);

        Assert.False(whitelist.Contains("0000000000000000000000000000000000000000000000000000000000000000"));
    }

    [Fact]
    public void Ignores_CommentsAndEmptyLines()
    {
        File.WriteAllText(
            Path.Combine(_tempDir, "rules", "known_good_hashes.txt"),
            "  # commentaire avec espaces\n\n   \nabcdef1234567890abcdef1234567890abcdef1234567890abcdef1234567890;Trucs\n");

        var paths = new JArvIsPaths(_tempDir);
        var whitelist = new InMemoryWhitelist(paths, NullLogger<InMemoryWhitelist>.Instance);

        Assert.True(whitelist.Contains("abcdef1234567890abcdef1234567890abcdef1234567890abcdef1234567890"));
    }

    [Fact]
    public void DoesNotThrow_WhenFileIsMissing()
    {
        var paths = new JArvIsPaths(_tempDir);
        var whitelist = new InMemoryWhitelist(paths, NullLogger<InMemoryWhitelist>.Instance);

        Assert.False(whitelist.Contains("abcdef1234567890abcdef1234567890abcdef1234567890abcdef1234567890"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { /* nettoyage best-effort */ }
    }
}

using System.Security.Cryptography;
using System.Text;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class KnownBadHashStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _badHashesFile;

    public KnownBadHashStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_kb_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        Directory.CreateDirectory(Path.Combine(_tempDir, "rules"));
        _badHashesFile = Path.Combine(_tempDir, "rules", "known_bad_hashes.txt");
    }

    [Fact]
    public void Contains_ReturnsTrue_ForEicarHash()
    {
        File.WriteAllText(
            _badHashesFile,
            "275a021bbfb6489e54d471899f7db9d1663fc695ec2fe2a2c4538aabf651fd0f;EICAR-Test-File\n");

        var paths = new JArvIsPaths(_tempDir);
        using var store = new KnownBadHashStore(paths, NullLogger<KnownBadHashStore>.Instance);

        Assert.True(store.TryGetName("275a021bbfb6489e54d471899f7db9d1663fc695ec2fe2a2c4538aabf651fd0f", out var name));
        Assert.Equal("EICAR-Test-File", name);
    }

    [Fact]
    public void Contains_ReturnsFalse_ForUnknownHash()
    {
        File.WriteAllText(
            _badHashesFile,
            "275a021bbfb6489e54d471899f7db9d1663fc695ec2fe2a2c4538aabf651fd0f;EICAR-Test-File\n");

        var paths = new JArvIsPaths(_tempDir);
        using var store = new KnownBadHashStore(paths, NullLogger<KnownBadHashStore>.Instance);

        Assert.False(store.Contains("0000000000000000000000000000000000000000000000000000000000000000"));
    }

    [Fact]
    public void ReloadsAutomatically_WhenFileChanges()
    {
        const string hash1 = "1111111111111111111111111111111111111111111111111111111111111111";
        const string hash2 = "2222222222222222222222222222222222222222222222222222222222222222";

        File.WriteAllText(_badHashesFile, $"{hash1};Test1\n");

        var paths = new JArvIsPaths(_tempDir);
        using var store = new KnownBadHashStore(paths, NullLogger<KnownBadHashStore>.Instance);

        Assert.True(store.Contains(hash1));
        Assert.False(store.Contains(hash2));

        // Modifier le fichier avec un second hash
        File.WriteAllText(_badHashesFile, $"# mis à jour\n{hash2};Test2\n");
        File.SetLastWriteTimeUtc(_badHashesFile, DateTime.UtcNow.AddSeconds(2));

        Assert.False(store.Contains(hash1));
        Assert.True(store.TryGetName(hash2, out var reloadedName));
        Assert.Equal("Test2", reloadedName);
    }

    [Fact]
    public void RepositoryRulesFile_ContainsEicarHash()
    {
        // Assembler la chaîne EICAR en mémoire à partir de deux moitiés sans jamais l'écrire sur disque
        var half1 = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$";
        var half2 = "EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";
        var expectedHash = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.ASCII.GetBytes(half1 + half2)));

        var repoRoot = FindRepoRoot();
        var paths = new JArvIsPaths(repoRoot);
        using var store = new KnownBadHashStore(paths, NullLogger<KnownBadHashStore>.Instance);

        Assert.True(store.Contains(expectedHash));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JArvIs.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir.FullName;
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { /* nettoyage best-effort */ }
    }
}

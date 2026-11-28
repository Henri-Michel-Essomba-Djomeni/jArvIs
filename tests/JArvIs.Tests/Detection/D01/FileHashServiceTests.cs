using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using JArvIs.Detection.D01.Hashing;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class FileHashServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly InMemoryHashCache _cache = new();
    private readonly FileHashService _sut;

    public FileHashServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _sut = new FileHashService(_cache, NullLogger<FileHashService>.Instance);
    }

    [Fact]
    public async Task ComputeHashAsync_Abc_ReturnsExpectedSha256()
    {
        var file = WriteTempFile("abc");

        var hash = await _sut.ComputeHashAsync(file);

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
    }

    [Fact]
    public async Task ComputeHashAsync_UsesCache_OnSecondCall()
    {
        var file = WriteTempFile("abc");

        var spyCache = new SpyHashCache();
        var svc = new FileHashService(spyCache, NullLogger<FileHashService>.Instance);

        var r1 = await svc.ComputeHashAsync(file);
        Assert.Equal(1, spyCache.SetCalls);

        var r2 = await svc.ComputeHashAsync(file);
        Assert.Equal(1, spyCache.SetCalls);
        Assert.Equal(r1, r2);
    }

    [Fact]
    public async Task ComputeHashAsync_RecalculatesAfterModification()
    {
        var file = WriteTempFile("abc");
        var hash1 = await _sut.ComputeHashAsync(file);

        await Task.Delay(50);
        File.WriteAllText(file, "xyz", Encoding.UTF8);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(1));

        var hash2 = await _sut.ComputeHashAsync(file);

        Assert.NotNull(hash1);
        Assert.NotNull(hash2);
        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public async Task ComputeHashAsync_ReturnsNull_WhenFileDoesNotExist()
    {
        var result = await _sut.ComputeHashAsync(Path.Combine(_tempDir, "inexistant.bin"));
        Assert.Null(result);
    }

    [Fact]
    public async Task ComputeHashAsync_ReturnsNull_WhenPathIsWhitespace()
    {
        var result = await _sut.ComputeHashAsync("   ");
        Assert.Null(result);
    }

    [Fact]
    public async Task ComputeHashAsync_RetriesThreeTimesAndReturnsNull_WhenAccessDenied()
    {
        var file = WriteTempFile("abc");
        var user = WindowsIdentity.GetCurrent().User!;
        var denyRule = new FileSystemAccessRule(user, FileSystemRights.ReadData, AccessControlType.Deny);
        var info = new FileInfo(file);
        var security = info.GetAccessControl();
        security.AddAccessRule(denyRule);
        info.SetAccessControl(security);

        try
        {
            var sw = Stopwatch.StartNew();
            var hash = await _sut.ComputeHashAsync(file);
            sw.Stop();

            Assert.Null(hash);
            // 3 tentatives d'attente à 500 ms => au moins ~1400 ms (marge pour le scheduler)
            Assert.True(sw.ElapsedMilliseconds >= 1300,
                $"Durée attendue >= 1300 ms pour 3 réessais, observée : {sw.ElapsedMilliseconds} ms.");
        }
        finally
        {
            security.RemoveAccessRule(denyRule);
            info.SetAccessControl(security);
        }
    }

    [Fact]
    public async Task ComputeHashAsync_SucceedsOnRetry_WhenTemporaryLockIsReleased()
    {
        var file = WriteTempFile("abc");

        var lockStream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var releaseTask = Task.Run(async () =>
        {
            await Task.Delay(250);
            await lockStream.DisposeAsync();
        });

        var hash = await _sut.ComputeHashAsync(file);
        await releaseTask;

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
    }

    private string WriteTempFile(string content)
    {
        var path = Path.Combine(_tempDir, $"{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { /* nettoyage best-effort */ }
    }

    private sealed class SpyHashCache : IHashCache
    {
        private readonly InMemoryHashCache _inner = new();
        public int SetCalls;

        public string? TryGet(string filePath, long size, DateTime lastWriteUtc)
            => _inner.TryGet(filePath, size, lastWriteUtc);

        public void Set(string filePath, long size, DateTime lastWriteUtc, string hash)
        {
            Interlocked.Increment(ref SetCalls);
            _inner.Set(filePath, size, lastWriteUtc, hash);
        }
    }
}

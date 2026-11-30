using JArvIs.Detection.D01.Hashing;

namespace JArvIs.Tests.Detection.D01;

public sealed class InMemoryHashCacheTests
{
    [Fact]
    public void TryGet_ReturnsNull_WhenNotCached()
    {
        var cache = new InMemoryHashCache();
        Assert.Null(cache.TryGet("file.exe", 100, DateTime.UtcNow));
    }

    [Fact]
    public void Set_ThenTryGet_ReturnsHash()
    {
        var cache = new InMemoryHashCache();
        var now = DateTime.UtcNow;
        cache.Set("file.exe", 100, now, "abc123");
        Assert.Equal("abc123", cache.TryGet("file.exe", 100, now));
    }

    [Fact]
    public void TryGet_IsCaseInsensitiveOnPath()
    {
        var cache = new InMemoryHashCache();
        var now = DateTime.UtcNow;
        cache.Set(@"C:\Temp\File.EXE", 100, now, "abc123");
        Assert.Equal("abc123", cache.TryGet(@"c:\temp\file.exe", 100, now));
    }

    [Fact]
    public void TryGet_ReturnsNull_WhenSizeDiffers()
    {
        var cache = new InMemoryHashCache();
        var now = DateTime.UtcNow;
        cache.Set("file.exe", 100, now, "abc123");
        Assert.Null(cache.TryGet("file.exe", 200, now));
    }

    [Fact]
    public void TryGet_ReturnsNull_WhenDateDiffers()
    {
        var cache = new InMemoryHashCache();
        var now = DateTime.UtcNow;
        cache.Set("file.exe", 100, now, "abc123");
        Assert.Null(cache.TryGet("file.exe", 100, now.AddSeconds(1)));
    }
}

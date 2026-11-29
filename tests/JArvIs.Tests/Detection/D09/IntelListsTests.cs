using System.Net;
using JArvIs.Core.Paths;
using JArvIs.Detection.D09;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D09;

public sealed class IntelListsTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _badIpsPath;
    private readonly JArvIsPaths _paths;

    public IntelListsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_d09_lists_{Guid.NewGuid():N}");
        _paths = new JArvIsPaths(_tempRoot);
        var intelDir = Path.Combine(_paths.Rules, "intel");
        Directory.CreateDirectory(intelDir);
        _badIpsPath = Path.Combine(intelDir, "bad-ips.txt");
    }

    [Fact]
    public void LoadsFile_IgnoresCommentsAndBlanks_NormalizesIpv4AndIpv6()
    {
        File.WriteAllText(_badIpsPath, """
            # Commentaire
            
              203.0.113.50  
            2001:0db8:0000:0000:0000:0000:0000:0001
            ligne_invalide
            """);

        var lists = new IntelLists(_paths, NullLogger<IntelLists>.Instance);

        Assert.True(lists.Contains(IPAddress.Parse("203.0.113.50")));
        Assert.True(lists.Contains(IPAddress.Parse("2001:db8::1")));
        Assert.True(lists.Contains(IPAddress.Parse("::ffff:203.0.113.50")));
        Assert.False(lists.Contains(IPAddress.Parse("8.8.8.8")));
    }

    [Fact]
    public void ReloadsAutomatically_WhenFileChanges()
    {
        File.WriteAllText(_badIpsPath, "203.0.113.50\n");
        var lists = new IntelLists(_paths, NullLogger<IntelLists>.Instance);

        Assert.True(lists.Contains(IPAddress.Parse("203.0.113.50")));
        Assert.False(lists.Contains(IPAddress.Parse("198.51.100.77")));

        File.WriteAllText(_badIpsPath, "203.0.113.50\n198.51.100.77\n");
        File.SetLastWriteTimeUtc(_badIpsPath, DateTime.UtcNow.AddSeconds(5));

        Assert.True(lists.Contains(IPAddress.Parse("198.51.100.77")));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); }
        catch (IOException) { }
    }
}

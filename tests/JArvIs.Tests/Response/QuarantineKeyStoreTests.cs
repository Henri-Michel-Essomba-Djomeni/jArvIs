using JArvIs.Core.Paths;
using JArvIs.Response.Quarantine;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Response;

public class QuarantineKeyStoreTests
{
    [Fact]
    public void Key_IsGeneratedOnce_PersistedProtected_AndReadBackByANewInstance()
    {
        using var root = new TempRoot();
        var paths = new JArvIsPaths(root.Path);
        paths.EnsureCreated(applyPermissions: false);

        var first = new QuarantineKeyStore(paths).GetOrCreateKey();
        var again = new QuarantineKeyStore(paths).GetOrCreateKey();

        Assert.Equal(32, first.Length);
        Assert.Equal(first, again);

        var onDisk = File.ReadAllBytes(Path.Combine(paths.Config, "quarantine.key"));
        Assert.NotEqual(first, onDisk);
        Assert.DoesNotContain(Convert.ToHexString(first), Convert.ToHexString(onDisk));
    }
}
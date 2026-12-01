using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Decision.Config;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Decision;

public class AutonomyConfigProviderTests
{
    private static (AutonomyConfigProvider Provider, string File) Create(TempRoot root)
    {
        var paths = new JArvIsPaths(root.Path);
        paths.EnsureCreated(applyPermissions: false);
        return (new AutonomyConfigProvider(paths, NullLogger<AutonomyConfigProvider>.Instance),
            Path.Combine(paths.Config, "autonomy.json"));
    }

    [Fact]
    public void MissingFile_IsCreatedWithDefaults()
    {
        using var root = new TempRoot();
        var (provider, file) = Create(root);

        var config = provider.Get();

        Assert.Equal(new AutonomyConfig(), config);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void InvalidValues_FallBackToDefaults()
    {
        using var root = new TempRoot();
        var (provider, file) = Create(root);
        File.WriteAllText(file, "{ \"observeBelow\": 80, \"autoActFrom\": 50, \"allowAutoActions\": false }");

        Assert.Equal(new AutonomyConfig(), provider.Get());
    }

    [Fact]
    public void ChangedFile_IsReloaded()
    {
        using var root = new TempRoot();
        var (provider, file) = Create(root);
        provider.Get();

        File.WriteAllText(file, "{ \"observeBelow\": 30, \"autoActFrom\": 60, \"allowAutoActions\": false }");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));   // garantit une date différente

        Assert.Equal(new AutonomyConfig(30, 60, false), provider.Get());
    }

    [Fact]
    public void Save_PersistsTheConfig_AndANewProviderReadsIt()
    {
        using var root = new TempRoot();
        var (provider, _) = Create(root);

        provider.Save(new AutonomyConfig(25, 75, false));

        Assert.Equal(new AutonomyConfig(25, 75, false), provider.Get());
        var paths = new JArvIsPaths(root.Path);
        var another = new AutonomyConfigProvider(paths, NullLogger<AutonomyConfigProvider>.Instance);
        Assert.Equal(new AutonomyConfig(25, 75, false), another.Get());
    }

    [Theory]
    [InlineData(0, 70)]
    [InlineData(70, 70)]
    [InlineData(80, 50)]
    [InlineData(40, 101)]
    public void Save_WithInvalidValues_Throws(int observeBelow, int autoActFrom)
    {
        using var root = new TempRoot();
        var (provider, _) = Create(root);

        Assert.Throws<ArgumentException>(() => provider.Save(new AutonomyConfig(observeBelow, autoActFrom, true)));
        Assert.Equal(new AutonomyConfig(), provider.Get());
    }

}
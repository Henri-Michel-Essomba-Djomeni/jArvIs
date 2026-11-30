using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class AdviceConfigTests
{
    private static (AdviceConfigProvider Provider, string FilePath) Create(TempRoot root)
    {
        var paths = new JArvIsPaths(root.Path);
        Directory.CreateDirectory(paths.Config);
        return (new AdviceConfigProvider(paths, NullLogger<AdviceConfigProvider>.Instance),
            Path.Combine(paths.Config, "advice.json"));
    }

    [Fact]
    public void Get_ReturnsDefaults_WhenFileIsMissing()
    {
        using var root = new TempRoot();
        var (provider, _) = Create(root);

        var config = provider.Get();

        Assert.True(config.Enabled);
        Assert.Equal(24, config.FrequencyHours);
        Assert.True(config.Categories.Audit);
        Assert.True(config.Categories.Habits);
        Assert.Equal(new TimeOnly(22, 0), config.QuietStart);
        Assert.Equal(new TimeOnly(7, 0), config.QuietEnd);
    }

    [Theory]
    [InlineData("{ invalid json")]
    [InlineData("{ \"frequencyHours\": 0 }")]
    [InlineData("{ \"quietHours\": [\"22:00\"] }")]
    [InlineData("{ \"quietHours\": [\"25:99\", \"07:00\"] }")]
    public void Get_ReturnsDefaults_WhenConfigIsInvalid(string json)
    {
        using var root = new TempRoot();
        var (provider, filePath) = Create(root);
        File.WriteAllText(filePath, json);

        var config = provider.Get();

        Assert.Equal(new AdviceConfig(), config);
    }

    [Fact]
    public void Get_ReloadsAutomatically_WhenFileChanges()
    {
        using var root = new TempRoot();
        var (provider, filePath) = Create(root);
        File.WriteAllText(filePath, """
            {
              "enabled": true,
              "frequencyHours": 24,
              "categories": { "audit": true, "habits": true },
              "quietHours": [ "22:00", "07:00" ]
            }
            """);

        Assert.True(provider.Get().Enabled);

        File.WriteAllText(filePath, """
            {
              "enabled": false,
              "frequencyHours": 12,
              "categories": { "audit": false, "habits": true },
              "quietHours": [ "23:00", "06:00" ]
            }
            """);
        File.SetLastWriteTimeUtc(filePath, DateTime.UtcNow.AddMinutes(1));

        var updated = provider.Get();
        Assert.False(updated.Enabled);
        Assert.Equal(12, updated.FrequencyHours);
        Assert.False(updated.Categories.Audit);
        Assert.True(updated.Categories.Habits);
        Assert.Equal(new TimeOnly(23, 0), updated.QuietStart);
        Assert.Equal(new TimeOnly(6, 0), updated.QuietEnd);
    }

    [Theory]
    [InlineData(21, 59, false)]
    [InlineData(22, 0, true)]   // borne de début inclusive
    [InlineData(23, 0, true)]
    [InlineData(3, 0, true)]
    [InlineData(6, 59, true)]
    [InlineData(7, 0, false)]   // borne de fin exclusive
    [InlineData(12, 0, false)]
    public void IsInQuietHours_HandlesMidnightCrossingAndBounds(int hour, int minute, bool expectedQuiet)
    {
        var config = new AdviceConfig();
        Assert.Equal(expectedQuiet, config.IsInQuietHours(new TimeOnly(hour, minute)));
    }

    [Theory]
    [InlineData(12, 59, false)]
    [InlineData(13, 0, true)]
    [InlineData(14, 59, true)]
    [InlineData(15, 0, false)]
    public void IsInQuietHours_HandlesSameDayRange(int hour, int minute, bool expectedQuiet)
    {
        var config = new AdviceConfig(true, 24, new AdviceCategories(), new TimeOnly(13, 0), new TimeOnly(15, 0));
        Assert.Equal(expectedQuiet, config.IsInQuietHours(new TimeOnly(hour, minute)));
    }

    [Fact]
    public void RepositoryConfigFile_IsValidAndMatchesDefaults()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JArvIs.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        var provider = new AdviceConfigProvider(new JArvIsPaths(dir!.FullName), NullLogger<AdviceConfigProvider>.Instance);
        Assert.Equal(new AdviceConfig(), provider.Get());
    }
}

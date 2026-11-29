using JArvIs.Core.Paths;
using JArvIs.Detection.D09;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D09;

public sealed class IntelConfigTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly JArvIsPaths _paths;

    public IntelConfigTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_d09_cfg_{Guid.NewGuid():N}");
        _paths = new JArvIsPaths(_tempRoot);
        Directory.CreateDirectory(_paths.Config);
    }

    [Fact]
    public void Load_ReturnsDefaults_WhenFileIsMissing()
    {
        var config = IntelConfig.Load(_paths, NullLogger.Instance);

        Assert.True(config.VirusTotalEnabled);
        Assert.Equal(4, config.RequestsPerMinute);
        Assert.Equal(500, config.RequestsPerDay);
    }

    [Fact]
    public void Load_ReturnsDefaults_WhenJsonIsInvalid()
    {
        File.WriteAllText(Path.Combine(_paths.Config, "intel.json"), "{ invalid json");

        var config = IntelConfig.Load(_paths, NullLogger.Instance);

        Assert.True(config.VirusTotalEnabled);
        Assert.Equal(4, config.RequestsPerMinute);
        Assert.Equal(500, config.RequestsPerDay);
    }

    [Fact]
    public void Load_ReadsConfiguredValues()
    {
        File.WriteAllText(Path.Combine(_paths.Config, "intel.json"), """
            {
              "virusTotalEnabled": false,
              "requestsPerMinute": 2,
              "requestsPerDay": 100
            }
            """);

        var config = IntelConfig.Load(_paths, NullLogger.Instance);

        Assert.False(config.VirusTotalEnabled);
        Assert.Equal(2, config.RequestsPerMinute);
        Assert.Equal(100, config.RequestsPerDay);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); }
        catch (IOException) { }
    }
}

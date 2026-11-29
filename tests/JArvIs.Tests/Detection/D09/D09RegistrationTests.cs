using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Detection;
using JArvIs.Detection.D09;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Detection.D09;

public sealed class D09RegistrationTests
{
    [Fact]
    public void AddJArvIsD09_ResolvesThreatIntelDetectorAmongDetectors()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsD09();

        using var provider = services.BuildServiceProvider();

        var detectors = provider.GetServices<IDetector>().ToList();
        var d09 = Assert.Single(detectors, d => d is ThreatIntelDetector);
        Assert.Equal("D09", d09.ModuleCode);
        Assert.Equal("Réputation", d09.Name);
        Assert.IsType<SqliteIntelCache>(provider.GetRequiredService<IIntelCache>());
        Assert.NotNull(provider.GetRequiredService<VirusTotalClient>());
        Assert.NotNull(provider.GetRequiredService<IntelLists>());
        Assert.NotNull(provider.GetRequiredService<RateLimiter>());
    }

    [Fact]
    public void AddJArvIsDetection_RegistersBothD01AndD09Detectors()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsDetection();

        using var provider = services.BuildServiceProvider();

        var detectors = provider.GetServices<IDetector>().ToList();
        Assert.Contains(detectors, d => d.ModuleCode == "D01");
        Assert.Contains(detectors, d => d is ThreatIntelDetector && d.ModuleCode == "D09");
    }
}

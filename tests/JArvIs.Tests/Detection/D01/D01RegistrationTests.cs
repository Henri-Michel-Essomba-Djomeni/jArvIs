using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Detection.D01;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D01.Heuristics;
using JArvIs.Detection.D01.Rules;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Detection.D01;

public sealed class D01RegistrationTests
{
    [Fact]
    public void AddJArvIsD01_RegistersAllServicesAndDetector()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsD01();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<InMemoryHashCache>(provider.GetRequiredService<IHashCache>());
        Assert.NotNull(provider.GetRequiredService<FileHashService>());
        Assert.IsType<InMemoryWhitelist>(provider.GetRequiredService<IWhitelist>());
        Assert.NotNull(provider.GetRequiredService<KnownBadHashStore>());
        Assert.NotNull(provider.GetRequiredService<PeAnalyzer>());

        var auth1 = provider.GetRequiredService<IAuthenticodeVerifier>();
        var auth2 = provider.GetRequiredService<IAuthenticodeVerifier>();
        Assert.IsType<AuthenticodeVerifier>(auth1);
        Assert.Same(auth1, auth2);

        var motw1 = provider.GetRequiredService<IMotwReader>();
        var motw2 = provider.GetRequiredService<IMotwReader>();
        Assert.IsType<MotwReader>(motw1);
        Assert.Same(motw1, motw2);

        var ruleEngine1 = provider.GetRequiredService<IRuleEngine>();
        var ruleEngine2 = provider.GetRequiredService<IRuleEngine>();
        Assert.IsType<SimpleRuleEngine>(ruleEngine1);
        Assert.Same(ruleEngine1, ruleEngine2); // Singleton

        var detectors = provider.GetServices<IDetector>().ToList();
        Assert.Contains(detectors, d => d is FileScanDetector && d.ModuleCode == "D01");

        var handlers = provider.GetServices<IIpcHandler>().ToList();
        var scanHandler = Assert.Single(handlers, h => h is ScanIpcHandler);
        Assert.Same(scanHandler, provider.GetRequiredService<IIpcHandler>());
        Assert.Contains("ScanPath", scanHandler.MessageTypes);
    }
}

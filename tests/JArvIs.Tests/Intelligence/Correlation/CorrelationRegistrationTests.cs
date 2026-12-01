using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Intelligence;
using JArvIs.Intelligence.Correlation;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Intelligence.Correlation;

public class CorrelationRegistrationTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsIntelligence();
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddJArvIsIntelligence_RegistersCorrelatorAndFeeder()
    {
        using var provider = BuildProvider();

        Assert.IsType<Correlator>(provider.GetRequiredService<ICorrelator>());
        Assert.Contains(provider.GetServices<IDetector>(), d => d is ProcessTreeFeeder && d.ModuleCode == "INTEL");
    }

    [Fact]
    public async Task FeederAndCorrelator_ShareTheSameProcessTree()
    {
        using var provider = BuildProvider();
        var feeder = provider.GetServices<IDetector>().OfType<ProcessTreeFeeder>().Single();
        var correlator = provider.GetRequiredService<ICorrelator>();
        var t0 = DateTimeOffset.UtcNow.AddMinutes(-1);

        SecurityEvent Started(int pid, int parent, DateTimeOffset start) => new(
            Guid.NewGuid(), start, "D02.Process", "ProcessStarted", pid, $@"C:\Temp\p{pid}.exe", null,
            new Dictionary<string, string>
            {
                ["ParentProcessId"] = parent.ToString(),
                ["StartTimeUtc"] = start.ToString("O")
            });

        var parentEvent = Started(100, 4, t0);
        var childEvent = Started(200, 100, t0.AddSeconds(1));
        await feeder.AnalyzeAsync(parentEvent, CancellationToken.None);
        await feeder.AnalyzeAsync(childEvent, CancellationToken.None);

        var parentIncident = correlator.Correlate(
            new Finding(Guid.NewGuid(), parentEvent.Id, "D02-PROC-TEST", Severity.High, 0.9, "test"), parentEvent);
        var childIncident = correlator.Correlate(
            new Finding(Guid.NewGuid(), childEvent.Id, "D03-NET-TEST", Severity.High, 0.9, "test"), childEvent);

        Assert.NotNull(parentIncident);
        Assert.NotNull(childIncident);
        Assert.Equal(parentIncident!.Id, childIncident!.Id);
    }
}

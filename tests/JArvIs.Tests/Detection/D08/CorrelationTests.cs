using JArvIs.Core;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Intelligence;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Tests.Detection.D08;

public sealed class CorrelationTests
{
    [FactIfCorrelatorPresent]
    public void D08Finding_PassedToCorrelator_DoesNotOpenIncident()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsIntelligence();

        using var provider = services.BuildServiceProvider();
        var correlator = provider.GetRequiredService<ICorrelator>();

        var ev = new SecurityEvent(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "D08.Audit",
            "AuditRequested",
            ProcessId: null,
            Path: null,
            Sha256: null,
            Data: new Dictionary<string, string>());

        var finding = new Finding(
            Guid.NewGuid(),
            ev.Id,
            "D08-FIREWALL",
            Severity.High,
            1.0,
            "Pare-feu désactivé.");

        var incident = correlator.Correlate(finding, ev);
        Assert.Null(incident);
    }

    private sealed class FactIfCorrelatorPresentAttribute : FactAttribute
    {
        public FactIfCorrelatorPresentAttribute()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddJArvIsCore();
            services.AddJArvIsIntelligence();

            using var provider = services.BuildServiceProvider();
            if (provider.GetService<ICorrelator>() is null)
                Skip = "corrélateur absent de la branche";
        }
    }
}

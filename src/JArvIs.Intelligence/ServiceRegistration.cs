using JArvIs.Core.Contracts;
using JArvIs.Intelligence.Advice;
using JArvIs.Intelligence.Correlation;
using JArvIs.Intelligence.Explanation;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Intelligence;

public static class ServiceRegistration
{
    // Pilier D : ajouter ici les enregistrements de JArvIs.Intelligence
    public static IServiceCollection AddJArvIsIntelligence(this IServiceCollection services)
    {
        services.AddJArvIsAdvice();

        // Corrélation (13.2) : le feeder et le corrélateur partagent la même instance de ProcessTree.
        services.AddSingleton<ProcessTree>();
        services.AddSingleton<ICorrelator, Correlator>();
        services.AddSingleton<IDetector, ProcessTreeFeeder>();

        // Assistant D11 (chapitre 24).
        services.AddJArvIsExplanation();

        return services;
    }
}

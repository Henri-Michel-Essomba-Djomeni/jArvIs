using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;
using JArvIs.Decision.Config;
using JArvIs.Decision.Planning;
using JArvIs.Decision.Safety;
using JArvIs.Decision.Scoring;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Decision;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsDecision(this IServiceCollection services)
    {
        services.AddSingleton(new ScoringWeights());
        services.AddSingleton<RiskScorer>();
        services.AddSingleton(_ => new ActionCooldown());
        services.AddSingleton(sp => ProtectedTargets.CreateDefault(sp.GetRequiredService<JArvIsPaths>()));
        services.AddSingleton<IProcessResolver, SystemProcessResolver>();
        services.AddSingleton<ActionPlanner>();
        services.AddSingleton<AutonomyConfigProvider>();
        services.AddSingleton<IDecisionEngine, DecisionEngine>();
        return services;
    }
}
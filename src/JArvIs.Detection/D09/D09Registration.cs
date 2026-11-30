using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01.Hashing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D09;

/// <summary>Enregistrement DI du module D09 — Réputation et Threat Intelligence.</summary>
public static class D09Registration
{
    public static IServiceCollection AddJArvIsD09(this IServiceCollection services)
    {
        services.TryAddSingleton<IHashCache, InMemoryHashCache>();
        services.TryAddSingleton<FileHashService>();

        services.AddSingleton(sp =>
        {
            var paths = sp.GetRequiredService<JArvIsPaths>();
            var logger = sp.GetRequiredService<ILogger<IntelConfig>>();
            return IntelConfig.Load(paths, logger);
        });
        services.AddSingleton<IntelLists>();
        services.AddSingleton(sp =>
        {
            var config = sp.GetRequiredService<IntelConfig>();
            return new RateLimiter(config.RequestsPerMinute, config.RequestsPerDay);
        });
        services.AddSingleton<IIntelCache, SqliteIntelCache>();
        services.TryAddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(10) });
        services.AddSingleton<VirusTotalClient>();
        services.AddSingleton<ThreatIntelDetector>();
        services.AddSingleton<IDetector>(sp => sp.GetRequiredService<ThreatIntelDetector>());
        return services;
    }
}

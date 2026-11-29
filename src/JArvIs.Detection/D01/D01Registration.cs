using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D01.Heuristics;
using JArvIs.Detection.D01.Rules;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01;

/// <summary>Enregistrement DI du module D01 — Analyse de fichiers.</summary>
public static class D01Registration
{
    public static IServiceCollection AddJArvIsD01(this IServiceCollection services)
    {
        services.AddSingleton<IHashCache, InMemoryHashCache>();
        services.AddSingleton<FileHashService>();
        services.AddSingleton<IWhitelist, InMemoryWhitelist>();
        services.AddSingleton<KnownBadHashStore>();
        services.AddSingleton<IRuleEngine>(sp =>
        {
            var paths = sp.GetRequiredService<JArvIsPaths>();
            var logger = sp.GetRequiredService<ILogger<SimpleRuleEngine>>();
            var engine = new SimpleRuleEngine(logger);
            engine.LoadRules(Path.Combine(paths.Rules, "d01"));
            return engine;
        });
        services.AddSingleton<PeAnalyzer>();
        services.AddSingleton<IAuthenticodeVerifier, AuthenticodeVerifier>();
        services.AddSingleton<IMotwReader, MotwReader>();
        services.AddSingleton<FileScanDetector>();
        services.AddSingleton<IDetector>(sp => sp.GetRequiredService<FileScanDetector>());
        services.AddSingleton<IIpcHandler, ScanIpcHandler>();
        return services;
    }
}

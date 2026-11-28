using JArvIs.Core.Contracts;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.DependencyInjection;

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
        services.AddSingleton<IDetector, FileScanDetector>();
        return services;
    }
}

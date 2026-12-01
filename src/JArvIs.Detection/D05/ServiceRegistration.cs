using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Detection.D05;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsD05(this IServiceCollection services)
    {
        services.AddSingleton(_ => DomainLists.Load(DomainLists.FindIntelFolder()));
        services.AddSingleton<UrlAnalyzer>();
        services.AddSingleton<IDetector, UrlDetector>();
        services.AddSingleton<IIpcHandler, UrlIpcHandler>();
        return services;
    }
}
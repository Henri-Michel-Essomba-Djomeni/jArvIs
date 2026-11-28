using JArvIs.Detection.D08;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Detection;

public static class ServiceRegistration
{
    // Pilier B : ajouter ici les enregistrements de JArvIs.Detection
    public static IServiceCollection AddJArvIsDetection(this IServiceCollection services)
    {
        services.AddJArvIsD08();
        return services;
    }
}

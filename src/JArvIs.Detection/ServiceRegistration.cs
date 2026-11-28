using JArvIs.Detection.D01;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Detection;

public static class ServiceRegistration
{
    // Pilier B : ajouter ici les enregistrements de JArvIs.Detection
    public static IServiceCollection AddJArvIsDetection(this IServiceCollection services)
    {
        services.AddJArvIsD01();   // D01 : analyse de fichiers et ScanPath (Valdez)

        return services;
    }
}
using JArvIs.Detection.D08;
using JArvIs.Detection.D01;
using JArvIs.Detection.D09;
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
        services.AddJArvIsD01();   // D01 : analyse de fichiers et ScanPath (Valdez)
        services.AddJArvIsD09();

        return services;
    }
}

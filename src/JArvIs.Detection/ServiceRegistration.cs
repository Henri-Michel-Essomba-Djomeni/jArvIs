using JArvIs.Detection.D01;
using JArvIs.Detection.D04;
using JArvIs.Detection.D05;
using JArvIs.Detection.D08;
using JArvIs.Detection.D09;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Detection;

public static class ServiceRegistration
{
    // Pilier B : ajouter ici les enregistrements de JArvIs.Detection
    public static IServiceCollection AddJArvIsDetection(this IServiceCollection services)
    {
        services.AddJArvIsD01();   // D01 : analyse de fichiers et ScanPath (Valdez)
        services.AddJArvIsD05();    // D05 :  (Belviane)
        services.AddJArvIsD04();   // D04 : protection des e-mails (Belviane)
        services.AddJArvIsD08();
        services.AddJArvIsD09();
        return services;
    }
}
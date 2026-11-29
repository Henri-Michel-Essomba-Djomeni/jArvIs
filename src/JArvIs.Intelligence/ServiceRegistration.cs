using JArvIs.Intelligence.Advice;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Intelligence;

public static class ServiceRegistration
{
    // Pilier D : ajouter ici les enregistrements de JArvIs.Intelligence
    public static IServiceCollection AddJArvIsIntelligence(this IServiceCollection services)
    {
        services.AddJArvIsAdvice();

        return services;
    }
}

using JArvIs.Core.Contracts;
using JArvIs.Response.Quarantine;
using JArvIs.Response.Safety;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Response;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsResponse(this IServiceCollection services)
    {
        services.AddSingleton<IQuarantineKeyStore, QuarantineKeyStore>();
        services.AddSingleton<QuarantineStore>();
        services.AddSingleton<IActionHandler, QuarantineHandler>();

        services.AddSingleton<PreconditionChecker>();
        services.AddSingleton<IResponder, Responder>();
        return services;
    }
}
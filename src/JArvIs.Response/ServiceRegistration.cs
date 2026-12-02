using JArvIs.Core.Contracts;
using JArvIs.Response.D12;
using JArvIs.Response.Network;
using JArvIs.Response.Processes;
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

        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<FirewallController>();
        services.AddSingleton<IActionHandler, FirewallHandler>();

        services.AddSingleton<ProcessController>();
        services.AddSingleton<IActionHandler, ProcessHandler>();

        services.AddSingleton<PreconditionChecker>();
        services.AddSingleton<IResponder, Responder>();

        services.AddJArvIsD12();   // D12 : récupération de compte (Belviane)
        return services;
    }
}
using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Response.D12;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsD12(this IServiceCollection services)
    {
        services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        services.AddSingleton<ILocalAccountResetter, LocalAccountResetter>();
        services.AddSingleton(sp =>
        {
            var paths = sp.GetService<JArvIsPaths>() ?? new JArvIsPaths();
            return RecoveryPolicy.LoadOrCreate(Path.Combine(paths.Config, "recovery.json"));
        });
        services.AddSingleton<RecoveryService>();
        services.AddSingleton<IIpcHandler, RecoveryIpcHandler>();
        return services;
    }
}
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Core.Config;

namespace JArvIs.Core;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsCore(this IServiceCollection services)
    {
        services.AddSingleton<EventBus>();
        services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<EventBus>());
        services.AddSingleton(_ => new RecentEvents());
        services.AddSingleton(_ => new JArvIsPaths());
        services.AddSingleton<Database>();
        services.AddSingleton<Migrator>();
        services.AddSingleton<IJournal, SqliteJournal>();
        services.AddSingleton<IModuleSwitch, ModuleSwitch>();
        return services;
    }
}
using JArvIs.Core.Bus;
using JArvIs.Core.Config;
using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JArvIs.Core;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<EventBus>();
        services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<EventBus>());
        services.AddSingleton(_ => new RecentEvents());

        services.AddSingleton(_ => new JArvIsPaths());
        services.AddSingleton<ModuleSwitch>();
        services.AddSingleton<IModuleSwitch>(sp => sp.GetRequiredService<ModuleSwitch>());

        services.AddSingleton<Database>();
        services.AddSingleton<Migrator>();
        services.AddSingleton<IJournal, SqliteJournal>();
        services.AddSingleton<IIncidentRepository, IncidentRepository>();
        services.AddSingleton<IActionRepository, ActionRepository>();
        services.AddSingleton<IPendingConfirmationRepository, PendingConfirmationRepository>();
        services.AddSingleton<IFeedbackRepository, FeedbackRepository>();
        services.AddSingleton<IRecoveryRepository, RecoveryRepository>();
        services.AddSingleton<IAdviceLogRepository, AdviceLogRepository>();
        services.AddSingleton<IQuarantineRepository, QuarantineRepository>();
        services.AddSingleton<IWhitelistRepository, WhitelistRepository>();
        services.AddSingleton<ICacheRepository, CacheRepository>();
        services.AddSingleton<IMaintenanceRepository, MaintenanceRepository>();
        return services;
    }
}
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Core;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsCore(this IServiceCollection services)
    {
        services.AddSingleton<EventBus>();
        services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<EventBus>());
        services.AddSingleton(_ => new RecentEvents());
        return services;
    }
}
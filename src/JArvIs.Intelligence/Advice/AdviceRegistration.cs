using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Intelligence.Advice;

/// <summary>Enregistrement DI du module D11 — Conseils de l'ami.</summary>
public static class AdviceRegistration
{
    public static IServiceCollection AddJArvIsAdvice(this IServiceCollection services)
    {
        services.AddSingleton<AdviceConfigProvider>();
        services.AddSingleton<IAuditSource, FileAuditSource>();
        services.AddSingleton<HabitCatalog>();
        services.AddSingleton<IAdviceLog, InMemoryAdviceLog>();
        services.AddSingleton<IAdviceRephraser, PassthroughRephraser>();
        services.AddSingleton<AdviceService>();
        services.AddSingleton<AdviceWorker>();
        services.AddSingleton<AdviceIpcHandler>();
        services.AddSingleton<IIpcHandler>(sp => sp.GetRequiredService<AdviceIpcHandler>());
        return services;
    }
}

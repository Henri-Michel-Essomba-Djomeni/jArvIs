using JArvIs.Core.Contracts;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Detection.D08;

/// <summary>Enregistrement DI du module D08 — Audit système.</summary>
public static class D08Registration
{
    public static IServiceCollection AddJArvIsD08(this IServiceCollection services)
    {
        services.AddSingleton<IRegistryReader, RegistryReader>();
        services.AddSingleton<IWmiReader, WmiReader>();
        services.AddSingleton<ILocalGroupReader, LocalGroupReader>();

        services.AddSingleton<IAuditCheck, FirewallCheck>();
        services.AddSingleton<IAuditCheck, DefenderCheck>();
        services.AddSingleton<IAuditCheck, UacCheck>();
        services.AddSingleton<IAuditCheck, Smb1Check>();
        services.AddSingleton<IAuditCheck, RdpCheck>();
        services.AddSingleton<IAuditCheck, GuestCheck>();
        services.AddSingleton<IAuditCheck, UpdatesCheck>();
        services.AddSingleton<IAuditCheck, BitlockerCheck>();
        services.AddSingleton<IAuditCheck, AutologonCheck>();
        services.AddSingleton<IAuditCheck, AdminsCheck>();
        services.AddSingleton<IAuditCheck, OutdatedSoftwareCheck>();
        services.AddSingleton<IAuditCheck, RunRiskyCheck>();

        services.AddSingleton<AuditEngine>();
        services.AddSingleton<IDetector, AuditDetector>();
        services.AddSingleton<IIpcHandler, AuditIpcHandler>();

        return services;
    }
}

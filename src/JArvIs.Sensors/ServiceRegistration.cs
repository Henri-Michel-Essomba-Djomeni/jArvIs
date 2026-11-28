using JArvIs.Core.Contracts;
using JArvIs.Sensors.D02;
using JArvIs.Sensors.D02.Files;
using JArvIs.Sensors.D02.Process;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Sensors;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsSensors(this IServiceCollection services)
    {
        // D02 : processus
        services.AddSingleton<ISensor, ProcessSensor>();
        services.AddSingleton<ISensor, FileSensor>();
        services.AddSingleton<IDetector, BehaviorDetector>();
        return services;
    }
}
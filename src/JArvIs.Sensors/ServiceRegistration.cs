using JArvIs.Core.Contracts;
using JArvIs.Sensors.D02;
using JArvIs.Sensors.D02.Files;
using JArvIs.Sensors.D02.Process;
using JArvIs.Sensors.D03;
using JArvIs.Sensors.D07;
using JArvIs.Sensors.D06;
using JArvIs.Sensors.D02.Registry;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Sensors;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsSensors(this IServiceCollection services)
    {
        // D02 : processus
        services.AddSingleton<ISensor, ProcessSensor>();
        services.AddSingleton(sp => new BaselineStore(BaselineStore.DefaultPath()));
        services.AddSingleton<IBaselinePorts>(sp => sp.GetRequiredService<BaselineStore>());
        services.AddSingleton<ISensor, NetworkSensor>();
        services.AddSingleton<IDetector, NetworkDetector>();
        services.AddSingleton<ITrustedDevices>(sp => new TrustedDevicesStore(TrustedDevicesStore.DefaultPath()));
        services.AddSingleton<ISensor, UsbSensor>();
        services.AddSingleton<IDetector, UsbDetector>();
        services.AddSingleton<IDetector, RansomwareDetector>();
        services.AddSingleton<IoSampler>();
        services.AddSingleton<IIoSampler>(sp => sp.GetRequiredService<IoSampler>());
        services.AddSingleton<ISensor>(sp => sp.GetRequiredService<IoSampler>());
        services.AddSingleton<ISensor, FileSensor>();
        services.AddSingleton<ISensor, RegistrySensor>();
        services.AddSingleton<IDetector, BehaviorDetector>();
        return services;
    }
}
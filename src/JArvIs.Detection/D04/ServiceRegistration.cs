using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D04;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsD04(this IServiceCollection services)
    {
        services.AddSingleton(_ => new EmlAnalyzer(LoadUrgencyWords()));

        services.AddSingleton<IDetector>(sp => new EmailDetector(
            sp.GetRequiredService<EmlAnalyzer>(),
            sp.GetRequiredService<IEventPublisher>(),
            Path.Combine(sp.GetRequiredService<JArvIsPaths>().Root, "tmp"),
            sp.GetRequiredService<ILogger<EmailDetector>>()));

        services.AddSingleton<ISensor>(sp => new InboxWatcher(
            sp.GetRequiredService<JArvIsPaths>().Inbox,
            sp.GetRequiredService<ILogger<InboxWatcher>>()));

        services.AddSingleton<IIpcHandler, EmailIpcHandler>();
        return services;
    }

    /// <summary>Contenu de rules/intel/urgency-words.txt ; null si absent (liste intégrée).</summary>
    private static IEnumerable<string>? LoadUrgencyWords()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "rules", "intel", "urgency-words.txt");
        return File.Exists(path) ? File.ReadAllLines(path) : null;
    }
}
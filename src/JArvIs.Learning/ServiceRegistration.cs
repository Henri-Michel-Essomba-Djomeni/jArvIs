using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using Microsoft.Extensions.DependencyInjection;

namespace JArvIs.Learning;

public static class ServiceRegistration
{
    public static IServiceCollection AddJArvIsLearning(this IServiceCollection services)
    {
        services.AddSingleton<MlScoreAdjuster>(sp =>
        {
            var paths = sp.GetRequiredService<JArvIsPaths>();
            var recent = sp.GetService<RecentEvents>();
            Func<IEnumerable<Guid>, IReadOnlyList<SecurityEvent>>? lookup = null;
            if (recent is not null) lookup = recent.GetMany;
            return new MlScoreAdjuster(LearningPaths.ActiveModel(paths), lookup);
        });
        services.AddSingleton<IScoreAdjuster>(sp => sp.GetRequiredService<MlScoreAdjuster>());
        return services;
    }
}

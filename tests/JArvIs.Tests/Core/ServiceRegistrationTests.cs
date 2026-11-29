using JArvIs.Core;
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;
using JArvIs.Core.Storage;

namespace JArvIs.Tests.Core;

public class ServiceRegistrationTests
{
    [Fact]
    public void AddJArvIsCore_ExposesEventBusAsPublisher_AndRecentEventsAsSingleton()
    {
        using var provider = new ServiceCollection().AddJArvIsCore().BuildServiceProvider();

        var bus = provider.GetRequiredService<EventBus>();
        Assert.Same(bus, provider.GetRequiredService<IEventPublisher>());
        Assert.Same(provider.GetRequiredService<RecentEvents>(), provider.GetRequiredService<RecentEvents>());
    }

    [Fact]
    public void AddJArvIsCore_ProvidesSqliteJournal()
    {
        using var provider = new ServiceCollection().AddJArvIsCore().BuildServiceProvider();

        Assert.IsType<SqliteJournal>(provider.GetRequiredService<IJournal>());
    }

    [Fact]
    public void AddJArvIsCore_ProvidesTheRepositories()
    {
        using var provider = new ServiceCollection().AddJArvIsCore().BuildServiceProvider();

        Assert.IsType<IncidentRepository>(provider.GetRequiredService<IIncidentRepository>());
        Assert.IsType<ActionRepository>(provider.GetRequiredService<IActionRepository>());
        Assert.IsType<PendingConfirmationRepository>(provider.GetRequiredService<IPendingConfirmationRepository>());
        Assert.IsType<FeedbackRepository>(provider.GetRequiredService<IFeedbackRepository>());
        Assert.IsType<AdviceLogRepository>(provider.GetRequiredService<IAdviceLogRepository>());
        Assert.IsType<QuarantineRepository>(provider.GetRequiredService<IQuarantineRepository>());
        Assert.IsType<WhitelistRepository>(provider.GetRequiredService<IWhitelistRepository>());
        Assert.IsType<CacheRepository>(provider.GetRequiredService<ICacheRepository>());
        Assert.IsType<MaintenanceRepository>(provider.GetRequiredService<IMaintenanceRepository>());
    }

}
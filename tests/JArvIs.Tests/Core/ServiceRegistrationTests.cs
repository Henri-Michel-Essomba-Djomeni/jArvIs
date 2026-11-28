using JArvIs.Core;
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;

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
}
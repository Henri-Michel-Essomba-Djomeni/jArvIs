using JArvIs.Core.Bus;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Bus;

public class EventBusTests
{
    [Fact]
    public async Task Publish_100Events_ReadsThem100InOrder()
    {
        var bus = new EventBus();
        var sent = Enumerable.Range(0, 100).Select(_ => TestEvents.New()).ToList();

        foreach (var e in sent)
            await bus.PublishAsync(e, CancellationToken.None);

        var received = new List<Guid>();
        while (bus.Events.Reader.TryRead(out var e))
            received.Add(e.Id);

        Assert.Equal(sent.Select(e => e.Id), received);
        Assert.Equal(0, bus.DroppedEvents);
    }

    [Fact]
    public async Task Publish_10001EventsWithoutReader_DroppedEventsIsOne()
    {
        var bus = new EventBus();

        for (var i = 0; i < 10_001; i++)
            await bus.PublishAsync(TestEvents.New(), CancellationToken.None);

        Assert.Equal(1, bus.DroppedEvents);
    }
}
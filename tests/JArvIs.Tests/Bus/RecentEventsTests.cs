using JArvIs.Core.Bus;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Bus;

public class RecentEventsTests
{
    [Fact]
    public void Add_ThenTryGet_ReturnsTheEvent()
    {
        var recent = new RecentEvents();
        var e = TestEvents.New();

        recent.Add(e);

        Assert.True(recent.TryGet(e.Id, out var found));
        Assert.Equal(e, found);
    }

    [Fact]
    public void Add_BeyondCapacity_OldestDisappears()
    {
        var recent = new RecentEvents(capacity: 3);
        var events = Enumerable.Range(0, 4).Select(_ => TestEvents.New()).ToList();

        foreach (var e in events) recent.Add(e);

        Assert.False(recent.TryGet(events[0].Id, out _));
        Assert.True(recent.TryGet(events[3].Id, out _));
        Assert.Equal(3, recent.Count);
    }

    [Fact]
    public void GetMany_IgnoresUnknownIds()
    {
        var recent = new RecentEvents();
        var known = TestEvents.New();
        recent.Add(known);

        var result = recent.GetMany(new[] { known.Id, Guid.NewGuid() });

        Assert.Single(result);
        Assert.Equal(known.Id, result[0].Id);
    }
}
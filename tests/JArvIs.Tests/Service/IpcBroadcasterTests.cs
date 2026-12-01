using System.Text.Json;
using JArvIs.Service.Ipc;

namespace JArvIs.Tests.Service;

public class IpcBroadcasterTests
{
    [Fact]
    public async Task Notify_SendsALineWithTypeAndPayload_AndNoId()
    {
        var broadcaster = new IpcBroadcaster();
        var received = new List<string>();
        using var registration = broadcaster.Register((line, _) =>
        {
            received.Add(line);
            return Task.CompletedTask;
        });

        await broadcaster.NotifyAsync("StatusChanged", new { state = "Attention" }, CancellationToken.None);

        var line = Assert.Single(received);
        using var document = JsonDocument.Parse(line);
        Assert.Equal("StatusChanged", document.RootElement.GetProperty("type").GetString());
        Assert.Equal("Attention", document.RootElement.GetProperty("payload").GetProperty("state").GetString());
        Assert.False(document.RootElement.TryGetProperty("id", out _));
    }

    [Fact]
    public async Task DisposedRegistration_ReceivesNothingMore()
    {
        var broadcaster = new IpcBroadcaster();
        var count = 0;
        var registration = broadcaster.Register((_, _) =>
        {
            count++;
            return Task.CompletedTask;
        });

        registration.Dispose();
        await broadcaster.NotifyAsync("StatusChanged", null, CancellationToken.None);

        Assert.Equal(0, count);
        Assert.Equal(0, broadcaster.ClientCount);
    }

    [Fact]
    public async Task ClientWhosePipeIsBroken_IsDroppedWithoutAffectingTheOthers()
    {
        var broadcaster = new IpcBroadcaster();
        var healthy = 0;
        using var broken = broadcaster.Register((_, _) => throw new IOException("tube fermé"));
        using var good = broadcaster.Register((_, _) =>
        {
            healthy++;
            return Task.CompletedTask;
        });

        await broadcaster.NotifyAsync("IncidentOpened", null, CancellationToken.None);
        await broadcaster.NotifyAsync("IncidentOpened", null, CancellationToken.None);

        Assert.Equal(2, healthy);
        Assert.Equal(1, broadcaster.ClientCount);
    }

    [Fact(Timeout = 30_000)]
    public async Task ClientThatNeverReads_IsDroppedAfterTheTimeout_WithoutBlockingTheOthers()
    {
        var broadcaster = new IpcBroadcaster(TimeSpan.FromMilliseconds(200));
        var healthy = 0;
        using var frozen = broadcaster.Register((_, token) => Task.Delay(System.Threading.Timeout.Infinite, token));
        using var good = broadcaster.Register((_, _) =>
        {
            healthy++;
            return Task.CompletedTask;
        });

        await broadcaster.NotifyAsync("IncidentOpened", null, CancellationToken.None);

        Assert.Equal(1, healthy);
        Assert.Equal(1, broadcaster.ClientCount);
    }

}
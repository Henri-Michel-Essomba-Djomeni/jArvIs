#if DEBUG
using JArvIs.Core.Bus;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Service.Debug;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Service;

public class DebugIpcHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task InjectEvent_PublishesTheEventAsReceived()
    {
        var bus = new EventBus();
        var handler = new DebugIpcHandler(bus, new ManualTimeProvider());
        var id = Guid.NewGuid();
        var json = $$"""
            {"id":"{{id}}","timestamp":"2026-11-28T10:00:00+00:00","source":"D03.Network","kind":"ConnectionOpened",
             "processId":4242,"data":{"RemoteAddress":"203.0.113.50","RemotePort":"4444"} }
            """;

        var result = await handler.HandleAsync("InjectEvent", TestJson.Parse(json), Ct);

        Assert.True(Assert.IsType<OkResponse>(result).Ok);
        Assert.True(bus.Events.Reader.TryRead(out var published));
        Assert.Equal(id, published.Id);
        Assert.Equal("ConnectionOpened", published.Kind);
        Assert.Equal(4242, published.ProcessId);
        Assert.Equal("203.0.113.50", published.Data["RemoteAddress"]);
    }

    [Fact]
    public async Task InjectEvent_FillsInAMissingIdTimestampAndData()
    {
        var bus = new EventBus();
        var time = new ManualTimeProvider();
        var handler = new DebugIpcHandler(bus, time);

        await handler.HandleAsync("InjectEvent", TestJson.Parse("{\"source\":\"Test\",\"kind\":\"DeviceArrived\"}"), Ct);

        Assert.True(bus.Events.Reader.TryRead(out var published));
        Assert.NotEqual(Guid.Empty, published.Id);
        Assert.Equal(time.GetUtcNow(), published.Timestamp);
        Assert.Empty(published.Data);
    }

    [Fact]
    public async Task InjectEvent_RequiresAdministratorRights_AndAPayload()
    {
        var handler = new DebugIpcHandler(new EventBus(), new ManualTimeProvider());

        Assert.True(handler.RequiresAdmin("InjectEvent"));
        var error = await Assert.ThrowsAsync<IpcException>(() => handler.HandleAsync("InjectEvent", default, Ct));
        Assert.Equal("bad_request", error.Code);
    }
}
#endif
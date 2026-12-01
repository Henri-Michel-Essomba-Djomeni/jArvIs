using JArvIs.Core.Contracts;
using JArvIs.Service.Ipc;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class IpcDispatcherTests
{
    private static (IpcDispatcher Dispatcher, FakeJournal Journal) Create(params IIpcHandler[] handlers)
    {
        var journal = new FakeJournal();
        return (new IpcDispatcher(handlers, journal, NullLogger<IpcDispatcher>.Instance), journal);
    }

    private static string Line(string type) => $"{{\"type\":\"{type}\",\"id\":\"1\"}}";

    [Fact]
    public async Task KnownType_ReturnsPayloadWithSameId()
    {
        var (dispatcher, _) = Create(new FakeIpcHandler("Ping"));

        var response = await dispatcher.DispatchAsync(Line("Ping"), () => false, CancellationToken.None);

        Assert.Null(response.Error);
        Assert.Equal("1", response.Id);
        Assert.NotNull(response.Payload);
    }

    [Fact]
    public async Task UnknownType_ReturnsUnknownType()
    {
        var (dispatcher, _) = Create();

        var response = await dispatcher.DispatchAsync(Line("Nope"), () => true, CancellationToken.None);

        Assert.Equal("unknown_type", response.Error);
        Assert.Equal("1", response.Id);
    }

    [Fact]
    public async Task AdminMessage_IsRefusedForNonAdmin_AndAcceptedForAdmin()
    {
        var (dispatcher, _) = Create(new FakeIpcHandler("SetModule", requiresAdmin: true));

        var denied = await dispatcher.DispatchAsync(Line("SetModule"), () => false, CancellationToken.None);
        var allowed = await dispatcher.DispatchAsync(Line("SetModule"), () => true, CancellationToken.None);

        Assert.Equal("admin_required", denied.Error);
        Assert.Null(allowed.Error);
    }

    [Fact]
    public async Task HandlerException_ReturnsInternal_AndIsJournaled()
    {
        var (dispatcher, journal) = Create(new FakeIpcHandler("Boom", throws: true));

        var response = await dispatcher.DispatchAsync(Line("Boom"), () => true, CancellationToken.None);

        Assert.Equal("internal", response.Error);
        Assert.Equal("Ipc", Assert.Single(journal.Entries).Category);
    }

    [Fact]
    public async Task InvalidJson_ReturnsBadRequest()
    {
        var (dispatcher, _) = Create();

        var response = await dispatcher.DispatchAsync("pas du json", () => true, CancellationToken.None);

        Assert.Equal("bad_request", response.Error);
    }

    [Fact]
    public async Task IpcException_IsReturnedAsItsCode_WithoutBeingJournaled()
    {
        var (dispatcher, journal) = Create(new ErrorIpcHandler("not_found"));

        var response = await dispatcher.DispatchAsync(Line("Fail"), () => true, CancellationToken.None);

        Assert.Equal("not_found", response.Error);
        Assert.Equal("1", response.Id);
        Assert.Empty(journal.Entries);
    }

}
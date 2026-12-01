using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using JArvIs.Core.Bus;
using JArvIs.Service;
using JArvIs.Service.Ipc;
using JArvIs.Service.Workers;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using JArvIs.Core.Contracts;

namespace JArvIs.Tests.Service;

public class IpcServerTests
{
    [Fact]
    public async Task Client_SendsGetStatus_AndReceivesTheAnswer()
    {
        var pipeName = "jarvis-test-" + Guid.NewGuid().ToString("N");   // évite le tube du vrai service
        var handler = new CoreIpcHandler(new EventBus(), new ServiceStatus());
        var dispatcher = new IpcDispatcher(new[] { handler }, new FakeJournal(), NullLogger<IpcDispatcher>.Instance);
        using var server = new IpcServer(dispatcher, NullLogger<IpcServer>.Instance, pipeName);

        await server.StartAsync(CancellationToken.None);
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(5000, CancellationToken.None);

            var utf8 = new UTF8Encoding(false);
            using var reader = new StreamReader(client, utf8);
            await using var writer = new StreamWriter(client, utf8) { AutoFlush = true, NewLine = "\n" };
            await writer.WriteLineAsync("{\"type\":\"GetStatus\",\"id\":\"abc\"}".AsMemory(), CancellationToken.None);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var line = await reader.ReadLineAsync(cts.Token);

            Assert.NotNull(line);
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            Assert.Equal("abc", root.GetProperty("id").GetString());
            var payload = root.GetProperty("payload");
            Assert.False(string.IsNullOrEmpty(payload.GetProperty("version").GetString()));
            Assert.Equal(0, payload.GetProperty("eventsProcessed").GetInt64());
            Assert.Equal(0, payload.GetProperty("droppedEvents").GetInt64());
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task TwoClients_CanBeConnectedAtTheSameTime()
    {
        var pipeName = "jarvis-test-" + Guid.NewGuid().ToString("N");
        var handler = new CoreIpcHandler(new EventBus(), new ServiceStatus());
        var dispatcher = new IpcDispatcher(new[] { handler }, new FakeJournal(), NullLogger<IpcDispatcher>.Instance);
        using var server = new IpcServer(dispatcher, NullLogger<IpcServer>.Instance, pipeName);

        await server.StartAsync(CancellationToken.None);
        try
        {
            using var first = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var second = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

            await first.ConnectAsync(5000, CancellationToken.None);
            await second.ConnectAsync(5000, CancellationToken.None);   // échouait avant la correction

            Assert.True(first.IsConnected);
            Assert.True(second.IsConnected);
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

        [Fact(Timeout = 60_000)]
    public async Task ConnectedClient_ReceivesNotificationsWithoutId()
    {
        var pipeName = "jarvis-test-" + Guid.NewGuid().ToString("N");
        var dispatcher = new IpcDispatcher(Array.Empty<IIpcHandler>(), new FakeJournal(), NullLogger<IpcDispatcher>.Instance);
        var broadcaster = new IpcBroadcaster();
        using var server = new IpcServer(dispatcher, NullLogger<IpcServer>.Instance, pipeName, broadcaster);

        await server.StartAsync(CancellationToken.None);
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(5000, CancellationToken.None);
            for (var i = 0; i < 100 && broadcaster.ClientCount == 0; i++)
                await Task.Delay(50, CancellationToken.None);
            Assert.Equal(1, broadcaster.ClientCount);

            using var reader = new StreamReader(client, new UTF8Encoding(false));
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var pending = reader.ReadLineAsync(cts.Token).AsTask();   // la lecture est déjà en cours quand on notifie

            await broadcaster.NotifyAsync("StatusChanged", new { state = "Menace" }, CancellationToken.None);
            var line = await pending;

            Assert.NotNull(line);
            using var document = JsonDocument.Parse(line);
            Assert.Equal("StatusChanged", document.RootElement.GetProperty("type").GetString());
            Assert.False(document.RootElement.TryGetProperty("id", out _));
            Assert.Equal("Menace", document.RootElement.GetProperty("payload").GetProperty("state").GetString());
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

}
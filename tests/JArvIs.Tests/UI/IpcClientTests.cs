using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using JArvIs.UI.Services;
using Xunit;

namespace JArvIs.Tests.UI;

public class IpcClientTests
{
    internal static string NewPipeName() => "jarvis-test-" + Guid.NewGuid().ToString("N");

    internal static async Task WaitUntilAsync(Func<bool> condition, int seconds = 5)
    {
        var limit = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > limit) throw new TimeoutException("Condition jamais atteinte");
            await Task.Delay(10);
        }
    }

    /// <summary>Faux service : un tube nommé qui joue le rôle de IpcServer.</summary>
    internal sealed class FakeServer : IAsyncDisposable
    {
        private readonly string _name;
        private NamedPipeServerStream? _pipe;
        private StreamReader? _reader;
        private StreamWriter? _writer;

        public FakeServer(string name) => _name = name;

        public async Task AcceptAsync()
        {
            _pipe = new NamedPipeServerStream(_name, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await _pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(5));
            _reader = new StreamReader(_pipe, new UTF8Encoding(false));
            _writer = new StreamWriter(_pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        }

        public async Task<JsonElement> ReadRequestAsync()
        {
            var line = await _reader!.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
            using var doc = JsonDocument.Parse(line!);
            return doc.RootElement.Clone();
        }

        public Task SendAsync(string json) => _writer!.WriteLineAsync(json);

        public void Disconnect()
        {
            _pipe?.Dispose();
            _pipe = null;
        }

        public ValueTask DisposeAsync()
        {
            Disconnect();
            return ValueTask.CompletedTask;
        }
    }

    internal static async Task<(FakeServer server, IpcClient client)> ConnectAsync()
    {
        var name = NewPipeName();
        var server = new FakeServer(name);
        var accept = server.AcceptAsync();   // le tube existe avant le démarrage du client
        var client = new IpcClient(name);
        client.Start();
        await accept;
        await WaitUntilAsync(() => client.IsConnected);
        return (server, client);
    }

    [Fact]
    public async Task Response_is_matched_by_id()
    {
        var (server, client) = await ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var call = client.RequestAsync("GetStatus");
        var request = await server.ReadRequestAsync();

        Assert.Equal("GetStatus", request.GetProperty("type").GetString());
        var id = request.GetProperty("id").GetString();
        await server.SendAsync($$$"""{"id":"{{{id}}}","type":"GetStatus","payload":{"version":"1.0"}}""");

        var payload = await call.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("1.0", payload.GetProperty("version").GetString());
    }

    [Fact]
    public async Task Two_requests_get_their_own_answers_even_in_reverse_order()
    {
        var (server, client) = await ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var callA = client.RequestAsync("A");
        var requestA = await server.ReadRequestAsync();
        var callB = client.RequestAsync("B");
        var requestB = await server.ReadRequestAsync();
        var idA = requestA.GetProperty("id").GetString();
        var idB = requestB.GetProperty("id").GetString();

        // On répond à B avant A.
        await server.SendAsync($$$"""{"id":"{{{idB}}}","type":"B","payload":{"r":"reponse-B"}}""");
        await server.SendAsync($$$"""{"id":"{{{idA}}}","type":"A","payload":{"r":"reponse-A"}}""");
       

        Assert.Equal("reponse-A", (await callA.WaitAsync(TimeSpan.FromSeconds(5))).GetProperty("r").GetString());
        Assert.Equal("reponse-B", (await callB.WaitAsync(TimeSpan.FromSeconds(5))).GetProperty("r").GetString());
    }

    [Fact]
    public async Task Message_without_id_is_a_notification()
    {
        var (server, client) = await ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var received = new TaskCompletionSource<(string type, JsonElement payload)>();
        client.NotificationReceived += (type, payload) => received.TrySetResult((type, payload));

        await server.SendAsync("""{"type":"IncidentOpened","payload":{"n":1}}""");

        var (receivedType, receivedPayload) = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("IncidentOpened", receivedType);
        Assert.Equal(1, receivedPayload.GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task Error_response_throws_IpcException_with_code()
    {
        var (server, client) = await ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        var call = client.RequestAsync("Quarantine");
        var request = await server.ReadRequestAsync();
        await server.SendAsync($$"""{"id":"{{request.GetProperty("id").GetString()}}","error":"admin_required"}""");

        var error = await Assert.ThrowsAsync<IpcException>(() => call);
        Assert.Equal("admin_required", error.Code);
    }

    [Fact]
    public async Task Request_times_out_when_the_service_does_not_answer()
    {
        var (server, client) = await ConnectAsync();
        await using var _s = server;
        await using var _c = client;

        await Assert.ThrowsAsync<TimeoutException>(
            () => client.RequestAsync("GetStatus", null, TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public async Task Client_reconnects_after_the_connection_is_lost()
    {
        var name = NewPipeName();
        var server = new FakeServer(name);
        var accept = server.AcceptAsync();
        await using var client = new IpcClient(name);
        client.Start();
        await accept;
        await WaitUntilAsync(() => client.IsConnected);

        server.Disconnect();
        await WaitUntilAsync(() => !client.IsConnected);

        await using var secondServer = new FakeServer(name);
        await secondServer.AcceptAsync();                    // le client réessaie toutes les 1 à 10 s
        await WaitUntilAsync(() => client.IsConnected, seconds: 10);

        Assert.True(client.IsConnected);
    }

    [Fact]
    public async Task Request_when_not_connected_throws()
    {
        await using var client = new IpcClient(NewPipeName());   // jamais démarré

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.RequestAsync("GetStatus"));
    }
}
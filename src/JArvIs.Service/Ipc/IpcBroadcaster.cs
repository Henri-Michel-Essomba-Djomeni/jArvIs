using System.Collections.Concurrent;
using System.Text.Json;
using JArvIs.Core.Ipc;

namespace JArvIs.Service.Ipc;

/// <summary>Diffuse les notifications du service (sans id) à tous les clients connectés au tube.</summary>
public sealed class IpcBroadcaster : IIpcNotifier
{
    private readonly ConcurrentDictionary<Guid, Func<string, CancellationToken, Task>> _clients = new();
    private readonly TimeSpan _sendTimeout;

    /// <param name="sendTimeout">Durée maximale d'envoi à un client (5 s par défaut) : un client qui ne lit plus est abandonné.</param>
    public IpcBroadcaster(TimeSpan? sendTimeout = null) => _sendTimeout = sendTimeout ?? TimeSpan.FromSeconds(5);

    public int ClientCount => _clients.Count;

    /// <summary>Enregistre l'envoi d'un client connecté ; libérer la valeur renvoyée le retire.</summary>
    public IDisposable Register(Func<string, CancellationToken, Task> send)
    {
        var id = Guid.NewGuid();
        _clients[id] = send;
        return new Registration(this, id);
    }

    public Task NotifyAsync(string type, object? payload, CancellationToken ct = default)
    {
        var line = JsonSerializer.Serialize(new IpcNotification(type, payload), IpcJson.Options);

        // En parallèle : un client lent ne retarde pas les autres.
        return Task.WhenAll(_clients.Select(client => SendAsync(client.Key, client.Value, line, ct)));
    }

    private async Task SendAsync(Guid id, Func<string, CancellationToken, Task> send, string line, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_sendTimeout);

        try
        {
            await send(line, limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _clients.TryRemove(id, out _);   // ne lit plus : on l'abandonne plutôt que de bloquer le service
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            _clients.TryRemove(id, out _);   // client parti
        }
    }

    private sealed class Registration : IDisposable
    {
        private readonly IpcBroadcaster _owner;
        private readonly Guid _id;

        public Registration(IpcBroadcaster owner, Guid id)
        {
            _owner = owner;
            _id = id;
        }

        public void Dispose() => _owner._clients.TryRemove(_id, out _);
    }
}
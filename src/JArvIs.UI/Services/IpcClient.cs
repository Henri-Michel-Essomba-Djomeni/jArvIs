using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JArvIs.UI.Services;

/// <summary>Erreur renvoyée par le service : bad_request, unknown_type, admin_required, internal.</summary>
public sealed class IpcException : Exception
{
    public string Code { get; }
    public IpcException(string code) : base($"Erreur du service : {code}") => Code = code;
}

public sealed class IpcClient : IAsyncDisposable
{
    public const string DefaultPipeName = "jarvis-ipc";
    private readonly string _pipeName;
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);
    private static readonly int[] RetryDelaysSeconds = { 1, 2, 5, 10 };

    // Mêmes réglages que le service : camelCase, valeurs nulles omises.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private StreamWriter? _writer;
    private Task? _loop;

    public bool IsConnected { get; private set; }
    public IpcClient(string pipeName = DefaultPipeName) => _pipeName = pipeName;

    /// <summary>true = connecté, false = « Service injoignable ».</summary>
    public event Action<bool>? ConnectionChanged;

    /// <summary>Messages sans id envoyés par le service (pas encore émis aujourd'hui).</summary>
    public event Action<string, JsonElement>? NotificationReceived;

    public void Start() => _loop = Task.Run(() => RunAsync(_cts.Token));

    /// <summary>Envoie une requête et renvoie le payload de la réponse (ou default s'il n'y en a pas).
    /// Lève IpcException si le service répond par une erreur.</summary>
    public async Task<JsonElement> RequestAsync(
        string type, object? payload = null, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (!IsConnected || _writer is null)
            throw new InvalidOperationException("Service injoignable");

        var id = Guid.NewGuid().ToString();
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout ?? DefaultTimeout);

        try
        {
            var line = JsonSerializer.Serialize(new { type, id, payload }, JsonOptions);

            await _writeLock.WaitAsync(timeoutCts.Token);
            try { await _writer.WriteLineAsync(line.AsMemory(), timeoutCts.Token); }
            finally { _writeLock.Release(); }

            var response = await tcs.Task.WaitAsync(timeoutCts.Token);

            if (response.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                throw new IpcException(error.GetString()!);

            return response.TryGetProperty("payload", out var result) ? result : default;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Pas de réponse du service à {type}.");
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>Comme RequestAsync, mais convertit le payload en objet C#.</summary>
    public async Task<T?> RequestAsync<T>(
        string type, object? payload = null, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var result = await RequestAsync(type, payload, timeout, ct);
        return result.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            ? default
            : result.Deserialize<T>(JsonOptions);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(2000, ct);

                _writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                using var reader = new StreamReader(pipe, new UTF8Encoding(false));

                attempt = 0;
                SetConnected(true);

                string? line;
                while ((line = await reader.ReadLineAsync(ct)) is not null)
                    HandleLine(line);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception) { /* service absent ou coupure : on réessaie */ }

            // Connexion perdue : on débloque les requêtes en attente.
            foreach (var tcs in _pending.Values)
                tcs.TrySetException(new IOException("Connexion au service perdue"));
            _writer = null;
            SetConnected(false);

            var delay = RetryDelaysSeconds[Math.Min(attempt, RetryDelaysSeconds.Length - 1)];
            attempt++;
            try { await Task.Delay(TimeSpan.FromSeconds(delay), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void HandleLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;

        JsonElement root;
        try { using var doc = JsonDocument.Parse(line); root = doc.RootElement.Clone(); }
        catch (JsonException) { return; } // ligne invalide : ignorée

        if (root.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String
            && _pending.TryGetValue(idProp.GetString()!, out var tcs))
        {
            tcs.TrySetResult(root);
        }
        else if (root.TryGetProperty("type", out var typeProp) && typeProp.ValueKind == JsonValueKind.String)
        {
            var payload = root.TryGetProperty("payload", out var p) ? p : default;
            NotificationReceived?.Invoke(typeProp.GetString()!, payload);
        }
    }

    private void SetConnected(bool value)
    {
        if (IsConnected == value) return;
        IsConnected = value;
        ConnectionChanged?.Invoke(value);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop is not null) { try { await _loop; } catch { } }
        _cts.Dispose();
    }
}
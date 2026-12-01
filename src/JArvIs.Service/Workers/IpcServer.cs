using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using JArvIs.Core.Ipc;
using JArvIs.Service.Ipc;

namespace JArvIs.Service.Workers;

/// <summary>Tube nommé jarvis-ipc : une ligne JSON par message, une connexion par client (9.4).</summary>
public sealed class IpcServer : BackgroundService
{
    public const string DefaultPipeName = "jarvis-ipc";

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly IpcDispatcher _dispatcher;
    private readonly ILogger<IpcServer> _logger;
    private readonly string _pipeName;
    private readonly IpcBroadcaster? _broadcaster;
    private readonly ConcurrentDictionary<Task, byte> _clients = new();

    public IpcServer(IpcDispatcher dispatcher, ILogger<IpcServer> logger, string pipeName = DefaultPipeName,
        IpcBroadcaster? broadcaster = null)
    {
        _dispatcher = dispatcher;
        _logger = logger;
        _pipeName = pipeName;
        _broadcaster = broadcaster;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Tube nommé {Pipe} en écoute", _pipeName);

        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);

                var client = HandleClientAsync(pipe, stoppingToken);
                pipe = null;   // le client en est maintenant propriétaire
                _clients[client] = 0;
                _ = client.ContinueWith(t => _clients.TryRemove(t, out _), TaskScheduler.Default);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur sur le tube nommé, nouvelle tentative dans 1 s");
                try { await Task.Delay(1000, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
            finally
            {
                pipe?.Dispose();
            }
        }

        await Task.WhenAll(_clients.Keys);
    }

    private NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));

        // Le créateur doit pouvoir ouvrir d'autres instances du tube (sinon un seul client à la fois).
        using var current = WindowsIdentity.GetCurrent();
        if (current.User is { } owner)
            security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            _pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, security);   // tampons : une petite écriture ne bloque plus
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        try
        {
            await using (pipe)
            {
                using var reader = new StreamReader(pipe, Utf8, false, 4096, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, Utf8, 4096, leaveOpen: true)
                {
                    AutoFlush = true,
                    NewLine = "\n"
                };
                using var writeLock = new SemaphoreSlim(1, 1);

                // Réponses et notifications partagent le même tube : une seule écriture à la fois.
                async Task SendAsync(string json, CancellationToken token)
                {
                    await writeLock.WaitAsync(token);
                    try
                    {
                        await writer.WriteLineAsync(json.AsMemory(), token);
                    }
                    finally
                    {
                        writeLock.Release();
                    }
                }

                using var registration = _broadcaster?.Register(SendAsync);

                while (pipe.IsConnected && !ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct);
                    if (line is null) break;   // client déconnecté
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    var response = await _dispatcher.DispatchAsync(line, () => IsAdmin(pipe), ct);
                    await SendAsync(JsonSerializer.Serialize(response, IpcJson.Options), ct);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Arrêt du service.
        }
        catch (IOException)
        {
            // Client parti en cours d'échange.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur sur une connexion cliente");
        }
    }

    // L'identité du client n'est lisible qu'après une première lecture sur le tube.
    private static bool IsAdmin(NamedPipeServerStream pipe)
    {
        var isAdmin = false;
        pipe.RunAsClient(() =>
        {
            using var identity = WindowsIdentity.GetCurrent();
            isAdmin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        });
        return isAdmin;
    }
}
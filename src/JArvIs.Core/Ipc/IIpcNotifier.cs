namespace JArvIs.Core.Ipc;

public interface IIpcNotifier
{
    /// <summary>Envoie une notification (sans id) à toutes les interfaces connectées. Sans client connecté, ne fait rien.</summary>
    Task NotifyAsync(string type, object? payload, CancellationToken ct = default);
}
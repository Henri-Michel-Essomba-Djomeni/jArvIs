namespace JArvIs.Core.Contracts;

public interface ISensor
{
    string Name { get; }
    string ModuleCode { get; }
    Task StartAsync(IEventPublisher publisher, CancellationToken ct);
    Task StopAsync(CancellationToken ct);
}
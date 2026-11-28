using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IEventPublisher
{
    ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct = default);
}
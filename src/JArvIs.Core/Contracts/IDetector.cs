using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IDetector
{
    string Name { get; }
    string ModuleCode { get; }
    bool Handles(SecurityEvent securityEvent);
    Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct);
}
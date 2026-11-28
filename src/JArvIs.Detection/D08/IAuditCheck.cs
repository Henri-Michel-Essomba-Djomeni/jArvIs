namespace JArvIs.Detection.D08;

/// <summary>Contrat d'un contrôle d'audit système.</summary>
public interface IAuditCheck
{
    string Id { get; }
    Task<AuditItem> RunAsync(CancellationToken ct);
}

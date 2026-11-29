using JArvIs.Core.Models;

namespace JArvIs.Detection.D08;

/// <summary>Résultat d'un contrôle d'audit individuel.</summary>
public sealed record AuditItem(
    string Id,
    string Title,
    AuditStatus Status,
    Severity Severity,
    string Detail,
    string Recommendation);

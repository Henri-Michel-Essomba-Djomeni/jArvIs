namespace JArvIs.Core.Models;

public sealed record Finding(
    Guid Id,
    Guid EventId,
    string RuleId,       // ex. "D01-YARA-EICAR", "D06-MASS-MODIFY"
    Severity Severity,
    double Confidence,   // 0.0 à 1.0
    string Summary);
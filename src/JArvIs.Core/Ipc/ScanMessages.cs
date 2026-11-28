namespace JArvIs.Core.Ipc;

/// <summary>Requête IPC pour analyser un fichier à la demande.</summary>
public sealed record ScanPathRequest(string Path);

/// <summary>Résultat de l'analyse d'un fichier demandée par IPC.</summary>
public sealed record ScanPathResponse(
    string? Sha256,
    string Verdict,
    IReadOnlyList<ScanFindingDto> Findings);

/// <summary>Représentation sérialisable d'un finding retourné par ScanPath.</summary>
public sealed record ScanFindingDto(
    string RuleId,
    string Severity,
    double Confidence,
    string Summary);

using JArvIs.Core.Models;

namespace JArvIs.Detection.D01.Heuristics;

/// <summary>Détection heuristique basée sur l'emplacement du fichier.</summary>
public static class LocationRisk
{
    private static readonly string[] RiskySegments =
    [
        @"\AppData\Local\Temp\",
        @"\Downloads\",
        @"\AppData\Roaming\"
    ];

    /// <summary>
    /// Vérifie si le chemin correspond à un emplacement à risque.
    /// Retourne un <see cref="Finding"/> si c'est le cas, sinon <c>null</c>.
    /// </summary>
    public static Finding? Evaluate(string filePath, Guid eventId)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        foreach (var segment in RiskySegments)
        {
            if (filePath.Contains(segment, StringComparison.OrdinalIgnoreCase))
            {
                return new Finding(
                    Guid.NewGuid(),
                    eventId,
                    "D01-HEUR-RISKY-LOCATION",
                    Severity.Low,
                    0.3,
                    $"Fichier situé dans un emplacement à risque : {filePath}.");
            }
        }

        return null;
    }
}

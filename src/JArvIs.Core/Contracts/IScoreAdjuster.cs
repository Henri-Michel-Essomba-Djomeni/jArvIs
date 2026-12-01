using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IScoreAdjuster
{
    // Ajustement entre -15 et +15, ou 0 si aucun modèle n'est disponible.
    int Adjust(Incident incident, IReadOnlyList<Finding> findings, int currentScore);
}

using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Learning;

/// <summary>Modèle absent : aucun ajustement.</summary>
public sealed class NullScoreAdjuster : IScoreAdjuster
{
    public int Adjust(Incident incident, IReadOnlyList<Finding> findings, int currentScore) => 0;
}

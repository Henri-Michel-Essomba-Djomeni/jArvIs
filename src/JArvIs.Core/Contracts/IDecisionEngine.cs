using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IDecisionEngine
{
    Decision Decide(Incident incident, IReadOnlyList<Finding> findings, AutonomyConfig config);
}
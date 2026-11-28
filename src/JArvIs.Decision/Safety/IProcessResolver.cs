namespace JArvIs.Decision.Safety;

public interface IProcessResolver
{
    /// <summary>Nom et emplacement du processus, ou null s'il n'existe plus.</summary>
    ProcessIdentity? Resolve(int processId);
}
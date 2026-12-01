namespace JArvIs.Service.Orchestration;

/// <summary>Date de démarrage d'un processus, pour la cible « pid:&lt;n&gt;;start:&lt;date&gt; » du 11.7.</summary>
public interface IProcessStartTimeProvider
{
    /// <summary>Date UTC de démarrage, ou null si le processus n'existe plus ou est illisible.</summary>
    DateTimeOffset? GetStartTimeUtc(int processId);
}

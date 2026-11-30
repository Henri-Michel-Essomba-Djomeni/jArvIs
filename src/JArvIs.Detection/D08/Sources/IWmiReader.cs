namespace JArvIs.Detection.D08.Sources;

/// <summary>Abstraction des requêtes WMI pour les contrôles D08.</summary>
public interface IWmiReader
{
    /// <summary>
    /// Exécute une requête WQL dans l'espace de noms donné.
    /// Retourne <c>null</c> si l'espace de noms ou la classe WMI est absent.
    /// Lève une exception contrôlée en cas d'erreur d'exécution WMI.
    /// </summary>
    IReadOnlyList<IReadOnlyDictionary<string, object?>>? Query(string wmiNamespace, string wqlQuery);
}

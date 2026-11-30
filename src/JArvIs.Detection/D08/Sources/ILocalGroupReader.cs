namespace JArvIs.Detection.D08.Sources;

/// <summary>Abstraction de lecture des membres d'un groupe local Windows.</summary>
public interface ILocalGroupReader
{
    /// <summary>Retourne le nombre de membres du groupe local spécifié, ou <c>null</c> si indisponible.</summary>
    int? GetMemberCount(string groupName);
}

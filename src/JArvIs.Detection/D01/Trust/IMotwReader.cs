namespace JArvIs.Detection.D01.Trust;

/// <summary>Lecture du flux NTFS Zone.Identifier (Mark of the Web).</summary>
public interface IMotwReader
{
    /// <summary>
    /// Indique si le fichier provient d'Internet (ZoneId=3).
    /// Retourne <c>false</c> si le flux est absent, illisible ou indique une autre zone.
    /// </summary>
    bool IsFromInternet(string filePath);
}

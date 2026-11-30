namespace JArvIs.Detection.D01.Trust;

/// <summary>Liste blanche de hash connus et sûrs.</summary>
public interface IWhitelist
{
    /// <summary>Indique si le hash SHA-256 est dans la liste blanche.</summary>
    bool Contains(string sha256);
}

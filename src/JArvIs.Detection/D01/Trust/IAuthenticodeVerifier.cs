namespace JArvIs.Detection.D01.Trust;

/// <summary>Vérification de la signature Authenticode d'un fichier PE.</summary>
public interface IAuthenticodeVerifier
{
    /// <summary>
    /// Vérifie la signature Authenticode du fichier et retourne le résultat.
    /// </summary>
    SignatureInfo Verify(string filePath);
}

namespace JArvIs.Response.Quarantine;

public interface IQuarantineKeyStore
{
    /// <summary>Clé AES de 32 octets, générée au premier usage. Renvoie une copie à chaque appel.</summary>
    byte[] GetOrCreateKey();
}
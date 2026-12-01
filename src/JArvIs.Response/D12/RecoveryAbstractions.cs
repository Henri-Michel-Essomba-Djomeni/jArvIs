using System.Security.Cryptography;

namespace JArvIs.Response.D12;

/// <summary>Protège le secret TOTP au repos (DPAPI de la machine en production, simulé dans les tests).</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] data);
    byte[] Unprotect(byte[] data);
}

public sealed class DpapiSecretProtector : ISecretProtector
{
    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.LocalMachine);
    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.LocalMachine);
}

public enum AccountResetOutcome
{
    Done,
    /// <summary>Compte introuvable : inexistant, compte Microsoft ou compte de domaine.</summary>
    NotFound,
    /// <summary>Windows a refusé le mot de passe (règles de complexité).</summary>
    PasswordRejected,
    Failed
}

/// <summary>Réinitialise le mot de passe d'un compte local (25.4, étapes 5 et 6).</summary>
public interface ILocalAccountResetter
{
    AccountResetOutcome Reset(string account, string password, bool forceChangeAtLogon);
}
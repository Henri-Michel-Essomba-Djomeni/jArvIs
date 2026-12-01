using System.DirectoryServices.AccountManagement;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace JArvIs.Response.D12;

/// <summary>Réinitialise le mot de passe d'un compte local Windows (25.4, étapes 5 et 6).</summary>
[SupportedOSPlatform("windows")]
public sealed class LocalAccountResetter : ILocalAccountResetter
{
    public AccountResetOutcome Reset(string account, string password, bool forceChangeAtLogon)
    {
        try
        {
            using var context = new PrincipalContext(ContextType.Machine);
            using var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, account);

            // Introuvable : compte inexistant, compte Microsoft ou compte de domaine.
            if (user is null) return AccountResetOutcome.NotFound;

            user.SetPassword(password);
            if (forceChangeAtLogon) user.ExpirePasswordNow();
            user.Save();
            return AccountResetOutcome.Done;
        }
        catch (PasswordException)
        {
            // Windows refuse le mot de passe (longueur, complexité, historique).
            return AccountResetOutcome.PasswordRejected;
        }
        catch (Exception ex) when (ex is PrincipalException or UnauthorizedAccessException or COMException)
        {
            return AccountResetOutcome.Failed;
        }
    }
}
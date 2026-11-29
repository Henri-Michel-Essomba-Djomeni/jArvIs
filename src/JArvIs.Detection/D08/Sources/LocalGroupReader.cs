using System.DirectoryServices.AccountManagement;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D08.Sources;

/// <summary>Implémentation réelle de <see cref="ILocalGroupReader"/> via <see cref="PrincipalContext"/>.</summary>
public sealed class LocalGroupReader : ILocalGroupReader
{
    private readonly ILogger<LocalGroupReader> _logger;

    public LocalGroupReader(ILogger<LocalGroupReader> logger) => _logger = logger;

    public int? GetMemberCount(string groupName)
    {
        try
        {
            using var context = new PrincipalContext(ContextType.Machine);
            using var group = FindGroup(context, groupName);
            if (group is null)
                return null;

            using var members = group.GetMembers();
            var count = 0;
            foreach (var member in members)
            {
                using (member)
                    count++;
            }
            return count;
        }
        catch (Exception ex) when (ex is PrincipalException or UnauthorizedAccessException or COMException)
        {
            _logger.LogDebug(ex, "Impossible de lire les membres du groupe local {Groupe}.", groupName);
            return null;
        }
    }

    private static GroupPrincipal? FindGroup(PrincipalContext context, string groupName)
    {
        var group = GroupPrincipal.FindByIdentity(context, groupName);
        if (group is not null)
            return group;

        // Sur les Windows francophones (ou autres langues), le groupe Administrators s'appelle « Administrateurs ».
        if (string.Equals(groupName, "Administrators", StringComparison.OrdinalIgnoreCase))
        {
            var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Value;
            return GroupPrincipal.FindByIdentity(context, IdentityType.Sid, adminSid);
        }

        return null;
    }
}

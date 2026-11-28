using System.Security.AccessControl;
using System.Security.Principal;

namespace JArvIs.Core.Paths;

/// <summary>Tous les dossiers de données sous %ProgramData%\jArvIs. Aucun autre code n'écrit un chemin en dur.</summary>
public sealed class JArvIsPaths
{
    public JArvIsPaths(string? root = null)
    {
        Root = root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "jArvIs");
    }

    public string Root { get; }
    public string Logs => Path.Combine(Root, "logs");
    public string Db => Path.Combine(Root, "db");
    public string DbFile => Path.Combine(Db, "jarvis.db");
    public string Quarantine => Path.Combine(Root, "quarantine");
    public string Rules => Path.Combine(Root, "rules");
    public string Config => Path.Combine(Root, "config");
    public string Inbox => Path.Combine(Root, "inbox");

    /// <summary>Crée les dossiers manquants. Les droits ne sont posés qu'avec les privilèges administrateur.</summary>
    public void EnsureCreated(bool applyPermissions = true)
    {
        // Les droits du 8.2 écartent les non-administrateurs : sans élévation, on s'enfermerait dehors.
        if (applyPermissions && !IsElevated())
            throw new UnauthorizedAccessException(
                "Lancer en administrateur : %ProgramData%\\jArvIs est réservé aux administrateurs.");

        foreach (var dir in new[] { Root, Logs, Db, Quarantine, Rules, Config, Inbox })
            Directory.CreateDirectory(dir);

        if (!applyPermissions) return;
        // ... la suite (appels à Apply) reste inchangée

        Apply(Root, null);
        Apply(Db, null);
        Apply(Quarantine, null);
        Apply(Config, null);
        Apply(Logs, FileSystemRights.ReadAndExecute);   // utilisateurs : lecture
        Apply(Rules, FileSystemRights.ReadAndExecute);  // utilisateurs : lecture
        Apply(Inbox, FileSystemRights.Write);           // utilisateurs : écriture
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    // Administrateurs et SYSTEM : contrôle total ; les utilisateurs reçoivent seulement userRights (ou rien).
    private static void Apply(string path, FileSystemRights? userRights)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        void Allow(WellKnownSidType sid, FileSystemRights rights) =>
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid, null), rights, inherit, PropagationFlags.None, AccessControlType.Allow));

        Allow(WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
        Allow(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl);
        if (userRights is { } rights) Allow(WellKnownSidType.BuiltinUsersSid, rights);

        new DirectoryInfo(path).SetAccessControl(security);
    }
}
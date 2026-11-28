using JArvIs.Core.Paths;

namespace JArvIs.Decision.Safety;

/// <summary>Liste de protection absolue (10.5). Dans le doute, on protège.</summary>
public sealed class ProtectedTargets
{
    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost",
        "dwm", "explorer", "fontdrvhost", "MsMpEng", "SecurityHealthService", "JArvIs.Service", "JArvIs.UI"
    };

    private readonly string _windowsDir;
    private readonly string _windowsTemp;
    private readonly string[] _systemDirs;
    private readonly string[] _jarvisDirs;
    private readonly string[] _defenderDirs;
    private readonly int _ownProcessId;

    public ProtectedTargets(string windowsDir, IEnumerable<string> jarvisDirs,
        IEnumerable<string>? defenderDirs = null, int? ownProcessId = null)
    {
        _windowsDir = Normalize(windowsDir);
        _windowsTemp = Path.Combine(_windowsDir, "Temp");
        _systemDirs = new[] { Path.Combine(_windowsDir, "System32"), Path.Combine(_windowsDir, "SysWOW64") };
        _jarvisDirs = jarvisDirs.Select(Normalize).ToArray();
        _defenderDirs = (defenderDirs ?? Array.Empty<string>()).Select(Normalize).ToArray();
        _ownProcessId = ownProcessId ?? Environment.ProcessId;
    }

    public static ProtectedTargets CreateDefault(JArvIsPaths paths) => new(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        new[] { paths.Root, AppContext.BaseDirectory },
        new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender")
        });

    /// <summary>Tout sous %WINDIR% sauf %WINDIR%\Temp, plus les dossiers de jArvIs.</summary>
    public bool IsProtectedFile(string path)
    {
        string full;
        try
        {
            full = Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;   // chemin illisible : on ne touche à rien
        }

        if (IsUnder(full, _windowsDir) && !IsUnder(full, _windowsTemp)) return true;
        return _jarvisDirs.Any(dir => IsUnder(full, dir));
    }

    /// <summary>
    /// Un processus n'est protégé que si son nom ET son emplacement correspondent :
    /// un svchost.exe lancé depuis Downloads n'est pas protégé.
    /// </summary>
    public bool IsProtectedProcess(int processId, string? processName, string? imagePath)
    {
        if (processId is 0 or 4 || processId == _ownProcessId) return true;
        if (string.IsNullOrWhiteSpace(processName)) return false;

        var name = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        if (!ProtectedProcessNames.Contains(name)) return false;

        // Nom protégé mais emplacement inconnu : par prudence, on protège.
        if (string.IsNullOrWhiteSpace(imagePath)) return true;

        string directory;
        try
        {
            directory = Path.GetDirectoryName(Normalize(imagePath)) ?? "";
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }

        if (_systemDirs.Any(d => SameDirectory(directory, d))) return true;
        if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase) && SameDirectory(directory, _windowsDir)) return true;
        if (name.Equals("MsMpEng", StringComparison.OrdinalIgnoreCase) && _defenderDirs.Any(d => IsUnder(directory, d))) return true;
        if (name.StartsWith("JArvIs.", StringComparison.OrdinalIgnoreCase) && _jarvisDirs.Any(d => IsUnder(directory, d))) return true;
        return false;
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool SameDirectory(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // Le séparateur final évite que « C:\WindowsOther » soit pris pour un sous-dossier de « C:\Windows ».
    private static bool IsUnder(string path, string root) =>
        SameDirectory(path, root) || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
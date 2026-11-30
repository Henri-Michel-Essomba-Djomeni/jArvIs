namespace JArvIs.Sensors.D03;

internal static class ImagePaths
{
    /// <summary>Même définition que D02-PROC-RISKY-LOCATION (chapitre 16.7).</summary>
    public static bool IsRiskyLocation(string path)
    {
        string p = path.Replace('/', '\\');
        if (p.Contains(@"\AppData\Local\Programs\", StringComparison.OrdinalIgnoreCase)) return false;
        return p.Contains(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\AppData\Roaming\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Sous %ProgramFiles%, %ProgramFiles(x86)% ou %WINDIR% (chapitre 17.4, D03-CONN-UNKNOWN-APP).</summary>
    public static bool IsUnderTrustedRoots(string path)
    {
        string p = path.Replace('/', '\\');
        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        })
        {
            if (string.IsNullOrEmpty(root)) continue;
            if (p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Chemin de l'image du processus ; null si l'accès est refusé ou si le processus a disparu.</summary>
    public static string? TryGetProcessImage(int pid)
    {
        if (pid <= 4) return null;   // Idle et System n'ont pas d'image
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return p.MainModule?.FileName;
        }
        catch (Exception) { return null; }
    }
}

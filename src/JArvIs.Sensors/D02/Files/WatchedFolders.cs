namespace JArvIs.Sensors.D02.Files;

/// <summary>Quels dossiers surveiller, et lesquels ignorer (chapitre 16.5).</summary>
public static class WatchedFolders
{
    private static readonly string[] ProfileSubfolders = { "Documents", "Desktop", "Downloads", "Pictures" };
    private static readonly string[] SkippedProfiles = { "Public", "Default", "Default User", "All Users" };
    private static readonly string[] IgnoredSegments =
        { @"\.git\", @"\node_modules\", @"\bin\", @"\obj\", @"\$Recycle.Bin\" };

    private static string SystemDrive => Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";

    public static string DefaultUsersRoot() => SystemDrive + @"\Users";
    public static string DefaultLabRoot() => SystemDrive + @"\jarvis-lab";
    public static string DefaultJarvisRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "jArvIs");

    /// <summary>Le service tourne en SYSTEM : on énumère C:\Users\*, jamais le profil courant.</summary>
    public static IReadOnlyList<string> Enumerate(string usersRoot, string labRoot)
    {
        var result = new List<string>();
        try
        {
            if (Directory.Exists(usersRoot))
            {
                foreach (var profile in Directory.EnumerateDirectories(usersRoot))
                {
                    string name = Path.GetFileName(profile);
                    if (SkippedProfiles.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                    foreach (var sub in ProfileSubfolders)
                    {
                        string folder = Path.Combine(profile, sub);
                        if (Directory.Exists(folder)) result.Add(folder);
                    }
                }
            }
        }
        catch (UnauthorizedAccessException) { /* profil illisible : on continue avec ce qu'on a */ }
        catch (IOException) { }

        if (Directory.Exists(labRoot)) result.Add(labRoot);
        return result;
    }

    public static bool IsIgnored(string path, string? jarvisRoot)
    {
        string p = path.Replace('/', '\\');
        string withSlash = p.EndsWith('\\') ? p : p + "\\";

        foreach (var segment in IgnoredSegments)
            if (withSlash.Contains(segment, StringComparison.OrdinalIgnoreCase)) return true;

        if (jarvisRoot is not null)
        {
            string root = jarvisRoot.TrimEnd('\\');
            if (p.Equals(root, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

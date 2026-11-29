using System.Net;
using System.Net.Sockets;

namespace JArvIs.Detection.D09;

/// <summary>Filtre les adresses IP non routables et les processus système.</summary>
public static class IpPrivacyFilter
{
    /// <summary>
    /// Retourne true si l'adresse est privée (RFC 1918 / ULA), loopback, link-local,
    /// multicast ou non spécifiée. Les plages de documentation (ex. 203.0.113.0/24)
    /// sont traitées comme « publiques » pour les démonstrations et la liste locale.
    /// </summary>
    public static bool IsNonRoutable(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address)) return true;
        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return true;
        if (address.Equals(IPAddress.IPv6None)) return true;

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6SiteLocal)
                return true;

            byte[] v6 = address.GetAddressBytes();
            // fc00::/7 (Unique Local Addresses — équivalent IPv6 de RFC 1918)
            if ((v6[0] & 0xFE) == 0xFC)
                return true;

            return false;
        }

        byte[] bytes = address.GetAddressBytes();
        if (bytes.Length != 4)
            return false;

        // 0.0.0.0/8 (non spécifiée)
        if (bytes[0] == 0) return true;
        // 10.0.0.0/8 (RFC 1918)
        if (bytes[0] == 10) return true;
        // 127.0.0.0/8 (loopback)
        if (bytes[0] == 127) return true;
        // 169.254.0.0/16 (link-local)
        if (bytes[0] == 169 && bytes[1] == 254) return true;
        // 172.16.0.0/12 (RFC 1918)
        if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
        // 192.168.0.0/16 (RFC 1918)
        if (bytes[0] == 192 && bytes[1] == 168) return true;
        // 224.0.0.0/4 (multicast) et 240.0.0.0/4 (réservée / broadcast)
        if (bytes[0] >= 224) return true;

        return false;
    }

    /// <summary>
    /// Retourne true si le chemin du processus est situé sous %ProgramFiles%,
    /// %ProgramFiles(x86)% ou %WINDIR% (insensible à la casse).
    /// </summary>
    public static bool IsSystemProcessPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var normalized = NormalizePath(path);
        if (normalized.Length == 0)
            return false;

        foreach (var root in GetTrustedSystemRoots())
        {
            if (StartsWithFolder(normalized, root))
                return true;
        }

        return false;
    }

    /// <summary>Retourne true si le chemin est sous %WINDIR% (insensible à la casse).</summary>
    internal static bool IsWindowsDirectoryPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var normalized = NormalizePath(path);
        if (normalized.Length == 0)
            return false;

        foreach (var root in GetWindowsRoots())
        {
            if (StartsWithFolder(normalized, root))
                return true;
        }

        return false;
    }

    private static IEnumerable<string> GetTrustedSystemRoots()
    {
        yield return Environment.GetEnvironmentVariable("ProgramFiles") ?? string.Empty;
        yield return Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? string.Empty;
        yield return Environment.GetEnvironmentVariable("ProgramW6432") ?? string.Empty;
        yield return Environment.GetEnvironmentVariable("WINDIR") ?? string.Empty;
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    }

    private static IEnumerable<string> GetWindowsRoots()
    {
        yield return Environment.GetEnvironmentVariable("WINDIR") ?? string.Empty;
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    }

    private static string NormalizePath(string path)
    {
        var trimmed = path.Trim().Trim('"');
        if (trimmed.Length == 0)
            return string.Empty;

        var expanded = Environment.ExpandEnvironmentVariables(trimmed).Replace('/', '\\');
        if (Path.IsPathFullyQualified(expanded))
        {
            try
            {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Chemin mal formé : on conserve la version nettoyée pour comparaison.
            }
        }

        return expanded.TrimEnd('\\');
    }

    private static bool StartsWithFolder(string normalizedPath, string rawFolder)
    {
        if (string.IsNullOrWhiteSpace(rawFolder))
            return false;

        var folder = rawFolder.Trim().Replace('/', '\\').TrimEnd('\\');
        if (folder.Length == 0)
            return false;

        return normalizedPath.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && (normalizedPath.Length == folder.Length || normalizedPath[folder.Length] == '\\');
    }
}

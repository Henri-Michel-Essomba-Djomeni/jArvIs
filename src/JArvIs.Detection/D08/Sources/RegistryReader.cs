using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Sources;

/// <summary>Implémentation réelle de <see cref="IRegistryReader"/> via <see cref="RegistryKey"/>.</summary>
public sealed class RegistryReader : IRegistryReader
{
    private static readonly HashSet<string> SystemSids = new(StringComparer.OrdinalIgnoreCase)
    {
        "S-1-5-18",
        "S-1-5-19",
        "S-1-5-20",
        ".DEFAULT"
    };

    private readonly ILogger<RegistryReader> _logger;

    public RegistryReader(ILogger<RegistryReader> logger) => _logger = logger;

    public object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        return ExecuteSafe(() =>
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(valueName);
        }, "lecture de valeur", hive, subKey);
    }

    public IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey)
    {
        return ExecuteSafe<IReadOnlyList<string>?>(() =>
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey);
            return key?.GetSubKeyNames();
        }, "énumération des sous-clés", hive, subKey);
    }

    public IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey)
    {
        return ExecuteSafe<IReadOnlyDictionary<string, object?>?>(() =>
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey);
            if (key is null)
                return null;

            var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in key.GetValueNames())
            {
                if (!string.IsNullOrEmpty(name))
                    result[name] = key.GetValue(name);
            }
            return result;
        }, "lecture des valeurs", hive, subKey);
    }

    public IReadOnlyList<string>? GetLoadedUserProfileSids()
    {
        return ExecuteSafe<IReadOnlyList<string>?>(() =>
        {
            using var users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            return users.GetSubKeyNames()
                .Where(sid => !SystemSids.Contains(sid) && !sid.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }, "énumération des profils utilisateurs", RegistryHive.Users, string.Empty);
    }

    private T? ExecuteSafe<T>(Func<T?> action, string operation, RegistryHive hive, string subKey) where T : class?
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException or ObjectDisposedException or ArgumentException)
        {
            _logger.LogDebug(ex, "Accès registre impossible ({Operation}) sur {Hive}\\{SubKey}.", operation, hive, subKey);
            return null;
        }
    }
}

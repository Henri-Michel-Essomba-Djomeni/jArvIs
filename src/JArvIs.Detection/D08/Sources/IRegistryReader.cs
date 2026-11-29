using Microsoft.Win32;

namespace JArvIs.Detection.D08.Sources;

/// <summary>Abstraction de lecture du registre Windows pour les contrôles D08.</summary>
public interface IRegistryReader
{
    /// <summary>Lit une valeur du registre. Retourne <c>null</c> si absente ou inaccessible.</summary>
    object? GetValue(RegistryHive hive, RegistryView view, string subKey, string valueName);

    /// <summary>Énumère les noms des sous-clés. Retourne <c>null</c> si absente ou inaccessible.</summary>
    IReadOnlyList<string>? GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey);

    /// <summary>Énumère les paires (nom, valeur) d'une clé. Retourne <c>null</c> si absente ou inaccessible.</summary>
    IReadOnlyDictionary<string, object?>? GetValues(RegistryHive hive, RegistryView view, string subKey);

    /// <summary>Retourne les SID des profils utilisateurs chargés sous HKEY_USERS, ou <c>null</c> si inaccessible.</summary>
    IReadOnlyList<string>? GetLoadedUserProfileSids();
}

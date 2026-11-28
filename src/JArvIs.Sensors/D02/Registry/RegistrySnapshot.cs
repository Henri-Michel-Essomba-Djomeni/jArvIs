namespace JArvIs.Sensors.D02.Registry;

/// <summary>Résultat d'un relevé : valeurs lues, profils chargés dans HKEY_USERS, et indicateur « relevé complet ».</summary>
public sealed record RegistrySnapshot(
    IReadOnlyDictionary<RegistryValueId, string> Values,
    IReadOnlySet<string> LoadedSids,
    bool Complete);

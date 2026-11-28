namespace JArvIs.Sensors.D02.Registry;

/// <summary>Identifie une valeur du registre : clé complète (ex. HKLM\...\Run) et nom de la valeur.</summary>
public readonly record struct RegistryValueId(string Key, string ValueName);

namespace JArvIs.Sensors.D02.Registry;

/// <summary>Une valeur ajoutée (OldValue = null) ou modifiée entre deux relevés.</summary>
public sealed record RegistryValueChange(string Key, string ValueName, string? OldValue, string NewValue);

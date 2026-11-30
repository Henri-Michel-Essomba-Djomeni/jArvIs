namespace JArvIs.Sensors.D02.Files;

/// <summary>Contenu utile du flux Zone.Identifier (Mark of the Web).</summary>
public sealed record MotwInfo(int ZoneId, string? HostUrl, string? ReferrerUrl);

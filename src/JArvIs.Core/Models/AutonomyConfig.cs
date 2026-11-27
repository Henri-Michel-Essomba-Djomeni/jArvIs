namespace JArvIs.Core.Models;

public sealed record AutonomyConfig(
    int ObserveBelow = 40,    // en dessous : on observe seulement
    int AutoActFrom = 70,     // à partir de là : action automatique si réversible
    bool AllowAutoActions = true);
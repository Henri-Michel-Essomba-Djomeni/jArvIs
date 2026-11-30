namespace JArvIs.Learning;

/// <summary>
/// Schéma des caractéristiques (dossier v1.1, 14.3). FIGÉ en fin de Jour 3 : tout changement invalide
/// les jeux déjà générés et s'écrit à l'annexe D. L'ordre ci-dessous est celui du vecteur.
/// </summary>
public static class FeatureSchema
{
    public const int ModuleCount = 9;   // D01 à D09
    public const int Count = 18;

    public static readonly IReadOnlyList<string> Names = new[]
    {
        "findings_d01", "findings_d02", "findings_d03", "findings_d04", "findings_d05",
        "findings_d06", "findings_d07", "findings_d08", "findings_d09",
        "distinct_modules",
        "max_severity",           // 0 (Info) à 4 (Critical)
        "max_confidence",         // 0.0 à 1.0
        "has_from_internet",      // D01-HEUR-FROM-INTERNET
        "has_unsigned",           // D01-HEUR-UNSIGNED
        "has_network_or_bad_ip",  // finding D03-* ou D09-REP-BAD-IP
        "has_valid_signature",    // D01-TRUST-MS-SIGNED (ajout v1.1)
        "files_per_minute",       // fichiers créés ou modifiés par minute (ajout v1.1, D06)
        "trusted_usb",            // appareil USB de confiance (ajout v1.1)
    };
}

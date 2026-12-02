using JArvIs.Core.Models;

namespace JArvIs.Learning;

/// <summary>IncidentReport (ou findings + événements) vers vecteur de caractéristiques. Déterministe, sans état.</summary>
public static class FeatureExtractor
{
    public const string FromInternetRule = "D01-HEUR-FROM-INTERNET";
    public const string UnsignedRule = "D01-HEUR-UNSIGNED";
    public const string SignedRule = "D01-TRUST-MS-SIGNED";
    public const string BadIpRule = "D09-REP-BAD-IP";

    // Hypothèse à confirmer avec le Pilier C (D07) : clé de SecurityEvent.Data qui marque un appareil de confiance.
    public const string TrustedUsbKey = "Trusted";

    private static readonly string[] FileKinds = { "FileCreated", "FileModified", "FileRenamed" };

    public static float[] Extract(IncidentReport report) => Extract(report.Findings, report.Events);

    public static float[] Extract(IReadOnlyList<Finding> findings, IReadOnlyList<SecurityEvent>? events = null)
    {
        var v = new float[FeatureSchema.Count];
        var modules = new HashSet<string>(StringComparer.Ordinal);
        double maxConfidence = 0;
        var maxSeverity = 0;

        foreach (var f in findings)
        {
            var module = ModuleOf(f.RuleId);
            modules.Add(module);

            var index = ModuleIndex(module);
            if (index >= 0) v[index]++;

            maxSeverity = Math.Max(maxSeverity, (int)f.Severity);
            maxConfidence = Math.Max(maxConfidence, f.Confidence);

            if (f.RuleId == FromInternetRule) v[12] = 1;
            if (f.RuleId == UnsignedRule) v[13] = 1;
            if (module == "D03" || f.RuleId == BadIpRule) v[14] = 1;
            if (f.RuleId == SignedRule) v[15] = 1;
        }

        v[9] = modules.Count;
        v[10] = maxSeverity;
        v[11] = (float)maxConfidence;

        if (events is { Count: > 0 })
        {
            v[16] = FilesPerMinute(events);
            v[17] = events.Any(IsTrustedUsb) ? 1 : 0;
        }

        return v;
    }

    private static string ModuleOf(string ruleId)
    {
        var dash = ruleId.IndexOf('-');
        return dash > 0 ? ruleId[..dash] : ruleId;
    }

    // "D01" -> 0 ... "D09" -> 8 ; tout autre préfixe -> -1.
    private static int ModuleIndex(string module)
    {
        if (module.Length == 3 && module[0] == 'D' && char.IsDigit(module[1]) && char.IsDigit(module[2]))
        {
            var n = (module[1] - '0') * 10 + (module[2] - '0');
            if (n >= 1 && n <= FeatureSchema.ModuleCount) return n - 1;
        }
        return -1;
    }

    // Fichiers créés ou modifiés divisés par la durée en minutes (au moins 1 minute), plafonné à 1000.
    private static float FilesPerMinute(IReadOnlyList<SecurityEvent> events)
    {
        var files = events.Where(e => FileKinds.Contains(e.Kind)).ToList();
        if (files.Count == 0) return 0;

        var span = files.Max(e => e.Timestamp) - files.Min(e => e.Timestamp);
        var minutes = Math.Max(span.TotalMinutes, 1.0);
        return (float)Math.Min(files.Count / minutes, 1000.0);
    }

    private static bool IsTrustedUsb(SecurityEvent e) =>
        e.Source.StartsWith("D07", StringComparison.Ordinal)
        && e.Data.TryGetValue(TrustedUsbKey, out var value)
        && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}

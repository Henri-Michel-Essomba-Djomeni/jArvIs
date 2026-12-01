namespace JArvIs.Learning.Dataset;

/// <summary>
/// Décrit un profil d'incident synthétique par des plages et probabilités nommées,
/// avec un bruit contrôlé et l'application stricte des invariants de cohérence du schéma.
/// </summary>
public sealed class IncidentProfile
{
    public string Name { get; }
    public ProfileKind Kind { get; }
    public string? Scenario { get; }

    private readonly Func<Random, IDictionary<string, float>> _sampler;

    internal IncidentProfile(
        string name,
        ProfileKind kind,
        string? scenario,
        Func<Random, IDictionary<string, float>> sampler)
    {
        Name = name;
        Kind = kind;
        Scenario = scenario;
        _sampler = sampler;
    }

    /// <summary>Indique si le profil représente une menace (label 1) ou un comportement normal (label 0).</summary>
    public bool Label => Kind == ProfileKind.Threat;

    /// <summary>Indique s'il s'agit d'un profil normal difficile.</summary>
    public bool IsHardNormal => Kind == ProfileKind.HardNormal;

    /// <summary>Génère un vecteur cohérent à partir du générateur aléatoire fourni.</summary>
    public TrainingExample Sample(Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        var values = new Dictionary<string, float>(_sampler(rng), StringComparer.Ordinal);
        EnforceConsistency(values);

        var features = FeatureVectorMapper.Map(values);
        return new TrainingExample(features, Label, Source: "synthetic", Scenario: Scenario);
    }

    private static void EnforceConsistency(Dictionary<string, float> values)
    {
        string[] moduleNames =
        [
            "findings_d01", "findings_d02", "findings_d03",
            "findings_d04", "findings_d05", "findings_d06",
            "findings_d07", "findings_d08", "findings_d09"
        ];

        var distinctModules = 0;
        foreach (var module in moduleNames)
        {
            var count = MathF.Max(0f, MathF.Round(values.GetValueOrDefault(module)));
            values[module] = count;
            if (count > 0f)
                distinctModules++;
        }

        values["distinct_modules"] = distinctModules;

        var d01 = values["findings_d01"];
        var d03 = values["findings_d03"];
        var d09 = values["findings_d09"];

        if (distinctModules == 0)
        {
            values["max_severity"] = 0f;
            values["max_confidence"] = 0f;
            values["has_from_internet"] = 0f;
            values["has_unsigned"] = 0f;
            values["has_network_or_bad_ip"] = 0f;
            values["has_valid_signature"] = 0f;
        }
        else
        {
            var severity = Math.Clamp((int)MathF.Round(values.GetValueOrDefault("max_severity")), 0, 4);
            var confidence = Math.Clamp(values.GetValueOrDefault("max_confidence"), 0.05f, 1.0f);
            values["max_severity"] = severity;
            values["max_confidence"] = MathF.Round(confidence, 4);

            if (d01 <= 0f)
            {
                values["has_from_internet"] = 0f;
                values["has_unsigned"] = 0f;
                values["has_valid_signature"] = 0f;
            }
            else
            {
                values["has_from_internet"] = NormalizeFlag(values.GetValueOrDefault("has_from_internet"));
                var unsignedFlag = NormalizeFlag(values.GetValueOrDefault("has_unsigned"));
                var signedFlag = NormalizeFlag(values.GetValueOrDefault("has_valid_signature"));
                if (unsignedFlag == 1f && signedFlag == 1f)
                    signedFlag = 0f;

                values["has_unsigned"] = unsignedFlag;
                values["has_valid_signature"] = signedFlag;
            }

            values["has_network_or_bad_ip"] = (d03 > 0f || d09 > 0f)
                ? NormalizeFlag(values.GetValueOrDefault("has_network_or_bad_ip"))
                : 0f;
        }

        values["files_per_minute"] = MathF.Round(Math.Clamp(values.GetValueOrDefault("files_per_minute"), 0f, 1000f), 2);
        values["trusted_usb"] = NormalizeFlag(values.GetValueOrDefault("trusted_usb"));
    }

    private static float NormalizeFlag(float value) => value >= 0.5f ? 1f : 0f;
}

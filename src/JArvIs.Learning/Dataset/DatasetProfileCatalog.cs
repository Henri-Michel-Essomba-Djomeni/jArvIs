namespace JArvIs.Learning.Dataset;

/// <summary>
/// Catalogue des 13 profils synthétiques (6 menaces S1..S6 et 7 normaux dont 3 normaux difficiles).
/// Les plages et le bruit contrôlé garantissent le recouvrement des distributions entre les deux
/// classes afin qu'aucune caractéristique ne sépare les données de manière triviale.
/// </summary>
public static class DatasetProfileCatalog
{
    public static IReadOnlyList<IncidentProfile> ThreatProfiles { get; } = BuildThreatProfiles();
    public static IReadOnlyList<IncidentProfile> StandardNormalProfiles { get; } = BuildStandardNormalProfiles();
    public static IReadOnlyList<IncidentProfile> HardNormalProfiles { get; } = BuildHardNormalProfiles();

    public static IReadOnlyList<IncidentProfile> AllProfiles { get; } =
        ThreatProfiles.Concat(StandardNormalProfiles).Concat(HardNormalProfiles).ToArray();

    private static IReadOnlyList<IncidentProfile> BuildThreatProfiles() =>
    [
        // Profil S1 — Fichier de test connu (label 1, scenario "S1") :
        // D01 dominant (1..3), D02/D09 optionnels, sévérité 2..4 (médiane élevée) et ~25 % de variantes
        // discrètes (1 finding D01..D02, sévérité 1..3, confiance 0.45..0.78) qui recouvrent les outils dev.
        new IncidentProfile("Menace_S1_FichierConnu", ProfileKind.Threat, "S1", rng =>
        {
            var stealth = Chance(rng, 0.25);
            var d01 = stealth ? rng.Next(0, 2) : rng.Next(1, 4);
            var d02 = d01 == 0 ? 1 : MaybeCount(rng, 0.30, 1, 2);
            var d09 = MaybeCount(rng, stealth ? 0.15 : 0.40, 1, 2);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.78) ? 1f : 0f;
            var signedLolbin = d01 > 0 && unsignedFlag == 0f && Chance(rng, 0.35) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: d02,
                d03: MaybeCount(rng, 0.10, 1, 2),
                d08: MaybeCount(rng, 0.15, 1, 2),
                d09: d09,
                maxSeverity: stealth ? rng.Next(1, 4) : rng.Next(2, 5),
                maxConfidence: stealth ? Range(rng, 0.42f, 0.80f) : Range(rng, 0.62f, 0.98f),
                fromInternet: d01 > 0 && Chance(rng, 0.45) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: (d09 > 0 && Chance(rng, 0.55)) ? 1f : 0f,
                validSignature: signedLolbin,
                filesPerMinute: Chance(rng, 0.25) ? Range(rng, 1f, 35f) : 0f);
        }),

        // Profil S2 — Application inconnue (label 1, scenario "S2") :
        // Combine D01 + D02 + D03 + D09 ; ~30 % de variantes discrètes à 1-2 modules et confiance modérée
        // se superposent directement au profil normal difficile d'outil de développement non signé.
        new IncidentProfile("Menace_S2_ApplicationInconnue", ProfileKind.Threat, "S2", rng =>
        {
            var stealth = Chance(rng, 0.30);
            var d01 = stealth ? rng.Next(0, 2) : rng.Next(1, 4);
            var d02 = stealth ? rng.Next(0, 2) : rng.Next(1, 4);
            var d03 = stealth ? rng.Next(1, 2) : rng.Next(1, 4);
            var d09 = stealth ? MaybeCount(rng, 0.35, 1, 1) : rng.Next(0, 3);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.80) ? 1f : 0f;
            var signedLolbin = d01 > 0 && unsignedFlag == 0f && Chance(rng, 0.45) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: d02,
                d03: d03,
                d08: MaybeCount(rng, 0.15, 1, 2),
                d09: d09,
                maxSeverity: stealth ? rng.Next(1, 4) : rng.Next(2, 5),
                maxConfidence: stealth ? Range(rng, 0.38f, 0.78f) : Range(rng, 0.58f, 0.96f),
                fromInternet: d01 > 0 && Chance(rng, 0.65) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: (d03 > 0 || d09 > 0) && Chance(rng, stealth ? 0.55 : 0.88) ? 1f : 0f,
                validSignature: signedLolbin,
                filesPerMinute: Chance(rng, 0.40) ? Range(rng, 2f, 45f) : 0f);
        }),

        // Profil S3 — Ransomware simulé (label 1, scenario "S3") :
        // Activité D06 (1..4) et débit élevé (35..450 fichiers/min) ; ~28 % de variantes lentes (15..95 f/min,
        // gravité 1..3) recouvrent le profil sauvegarde et l'application légitime à écritures intensives.
        new IncidentProfile("Menace_S3_RansomwareSimule", ProfileKind.Threat, "S3", rng =>
        {
            var stealth = Chance(rng, 0.28);
            var d01 = MaybeCount(rng, stealth ? 0.25 : 0.50, 1, 2);
            var d02 = MaybeCount(rng, 0.45, 1, 3);
            var d06 = stealth ? rng.Next(1, 3) : rng.Next(1, 5);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.75) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: d02,
                d03: MaybeCount(rng, 0.15, 1, 2),
                d06: d06,
                d08: MaybeCount(rng, 0.10, 1, 2),
                d09: MaybeCount(rng, 0.15, 1, 2),
                maxSeverity: stealth ? rng.Next(1, 4) : rng.Next(2, 5),
                maxConfidence: stealth ? Range(rng, 0.42f, 0.80f) : Range(rng, 0.65f, 1.0f),
                fromInternet: d01 > 0 && Chance(rng, 0.35) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: MaybeCount(rng, 0.30, 1, 1),
                validSignature: d01 > 0 && unsignedFlag == 0f && Chance(rng, 0.25) ? 1f : 0f,
                filesPerMinute: stealth ? Range(rng, 18f, 95f) : Range(rng, 55f, 450f));
        }),

        // Profil S4 — Clé USB piégée (label 1, scenario "S4") :
        // Findings D07 (1..4) parfois accompagnés de D01/D02 ; ~10 % de bruit sur une clé habituellement
        // approuvée (trusted_usb = 1) et ~25 % de variantes à gravité modérée (1..2) recouvrent la clé USB normale.
        new IncidentProfile("Menace_S4_CleUsbPiegee", ProfileKind.Threat, "S4", rng =>
        {
            var stealth = Chance(rng, 0.25);
            var d07 = stealth ? rng.Next(1, 2) : rng.Next(1, 5);
            var d01 = MaybeCount(rng, 0.45, 1, 2);
            var d02 = MaybeCount(rng, 0.35, 1, 2);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.82) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: d02,
                d07: d07,
                d08: MaybeCount(rng, 0.10, 1, 2),
                maxSeverity: stealth ? rng.Next(1, 3) : rng.Next(2, 5),
                maxConfidence: stealth ? Range(rng, 0.38f, 0.76f) : Range(rng, 0.58f, 0.96f),
                fromInternet: 0f,
                unsignedFile: unsignedFlag,
                validSignature: d01 > 0 && unsignedFlag == 0f && Chance(rng, 0.20) ? 1f : 0f,
                filesPerMinute: Chance(rng, 0.30) ? Range(rng, 1f, 30f) : 0f,
                trustedUsb: Chance(rng, 0.08) ? 1f : 0f);
        }),

        // Profil S5 — E-mail piégé (label 1, scenario "S5") :
        // Findings D04 (1..4) avec pièce jointe D01 ou lien D05 optionnels ; ~25 % de signaux faibles
        // (1 finding D04, gravité 1..2, confiance 0.35..0.72) recouvrent les faux positifs e-mail normaux.
        new IncidentProfile("Menace_S5_EmailPiege", ProfileKind.Threat, "S5", rng =>
        {
            var stealth = Chance(rng, 0.25);
            var d04 = stealth ? 1 : rng.Next(1, 5);
            var d01 = MaybeCount(rng, stealth ? 0.20 : 0.50, 1, 2);
            var d05 = MaybeCount(rng, 0.40, 1, 2);
            var d09 = MaybeCount(rng, 0.25, 1, 2);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.75) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: MaybeCount(rng, 0.20, 1, 2),
                d04: d04,
                d05: d05,
                d08: MaybeCount(rng, 0.10, 1, 2),
                d09: d09,
                maxSeverity: stealth ? rng.Next(1, 3) : rng.Next(2, 5),
                maxConfidence: stealth ? Range(rng, 0.35f, 0.72f) : Range(rng, 0.58f, 0.95f),
                fromInternet: d01 > 0 && Chance(rng, 0.60) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: d09 > 0 && Chance(rng, 0.65) ? 1f : 0f,
                validSignature: d01 > 0 && unsignedFlag == 0f && Chance(rng, 0.25) ? 1f : 0f,
                filesPerMinute: Chance(rng, 0.15) ? Range(rng, 1f, 20f) : 0f);
        }),

        // Profil S6 — Lien d'hameçonnage (label 1, scenario "S6", ajouté pour couvrir S6) :
        // Findings D05 (1..4) parfois corrélés à D03/D09/D04 ; ~25 % de variantes faibles recouvrent la
        // navigation légitime avec faux positifs D05/D03.
        new IncidentProfile("Menace_S6_LienHameconnage", ProfileKind.Threat, "S6", rng =>
        {
            var stealth = Chance(rng, 0.25);
            var d05 = stealth ? 1 : rng.Next(1, 5);
            var d03 = MaybeCount(rng, 0.45, 1, 3);
            var d04 = MaybeCount(rng, 0.25, 1, 2);
            var d09 = MaybeCount(rng, 0.35, 1, 2);
            var d01 = MaybeCount(rng, 0.15, 1, 2);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.70) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d03: d03,
                d04: d04,
                d05: d05,
                d08: MaybeCount(rng, 0.12, 1, 2),
                d09: d09,
                maxSeverity: stealth ? rng.Next(1, 3) : rng.Next(2, 5),
                maxConfidence: stealth ? Range(rng, 0.35f, 0.72f) : Range(rng, 0.56f, 0.94f),
                fromInternet: d01 > 0 && Chance(rng, 0.70) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: (d03 > 0 || d09 > 0) && Chance(rng, 0.70) ? 1f : 0f,
                validSignature: d01 > 0 && unsignedFlag == 0f && Chance(rng, 0.30) ? 1f : 0f,
                filesPerMinute: Chance(rng, 0.12) ? Range(rng, 1f, 15f) : 0f);
        })
    ];

    private static IReadOnlyList<IncidentProfile> BuildStandardNormalProfiles() =>
    [
        // Profil Normal 1 — Installation d'un logiciel signé (label 0, scenario null) :
        // D01 (0..2) majoritairement signé (has_valid_signature = 1), gravité 0..2 (bruit vers 2), confiance 0.20..0.95.
        new IncidentProfile("Normal_LogicielSigne", ProfileKind.StandardNormal, null, rng =>
        {
            var d01 = rng.Next(0, 3);
            var validSig = d01 > 0 && Chance(rng, 0.85) ? 1f : 0f;
            return MakeMap(
                d01: d01,
                d02: MaybeCount(rng, 0.25, 1, 1),
                d04: MaybeCount(rng, 0.06, 1, 1),
                d08: MaybeCount(rng, 0.12, 1, 2),
                d09: MaybeCount(rng, 0.25, 1, 1),
                maxSeverity: rng.Next(0, Chance(rng, 0.20) ? 3 : 2),
                maxConfidence: Range(rng, 0.20f, 0.95f),
                fromInternet: d01 > 0 && Chance(rng, 0.45) ? 1f : 0f,
                unsignedFile: d01 > 0 && validSig == 0f && Chance(rng, 0.50) ? 1f : 0f,
                networkOrBadIp: MaybeCount(rng, 0.10, 1, 1),
                validSignature: validSig,
                filesPerMinute: Chance(rng, 0.55) ? Range(rng, 2f, 35f) : 0f);
        }),

        // Profil Normal 2 — Mise à jour de navigateur (label 0, scenario null) :
        // D01 signé, connexions D03 et vérifications D05/D09 occasionnelles, fichiers créés modérés.
        new IncidentProfile("Normal_MiseAJourNavigateur", ProfileKind.StandardNormal, null, rng =>
        {
            var d01 = rng.Next(0, 3);
            var d03 = MaybeCount(rng, 0.45, 1, 2);
            var validSig = d01 > 0 && Chance(rng, 0.88) ? 1f : 0f;
            return MakeMap(
                d01: d01,
                d03: d03,
                d05: MaybeCount(rng, 0.15, 1, 2),
                d08: MaybeCount(rng, 0.10, 1, 2),
                d09: MaybeCount(rng, 0.20, 1, 1),
                maxSeverity: rng.Next(0, Chance(rng, 0.18) ? 3 : 2),
                maxConfidence: Range(rng, 0.18f, 0.92f),
                fromInternet: d01 > 0 && Chance(rng, 0.30) ? 1f : 0f,
                unsignedFile: d01 > 0 && validSig == 0f ? 1f : 0f,
                networkOrBadIp: d03 > 0 && Chance(rng, 0.50) ? 1f : 0f,
                validSignature: validSig,
                filesPerMinute: Range(rng, 5f, 55f));
        }),

        // Profil Normal 3 — Sauvegarde modifiant beaucoup de fichiers (label 0, scenario null) :
        // files_per_minute élevé (35..260), D06 (0..2), parfois sur clé USB de confiance.
        new IncidentProfile("Normal_Sauvegarde", ProfileKind.StandardNormal, null, rng =>
        {
            var d01 = MaybeCount(rng, 0.35, 1, 1);
            var validSig = d01 > 0 && Chance(rng, 0.80) ? 1f : 0f;
            return MakeMap(
                d01: d01,
                d06: MaybeCount(rng, 0.45, 1, 2),
                d07: MaybeCount(rng, 0.20, 1, 1),
                d08: MaybeCount(rng, 0.10, 1, 1),
                maxSeverity: rng.Next(0, Chance(rng, 0.25) ? 4 : 3),
                maxConfidence: Range(rng, 0.20f, 0.88f),
                unsignedFile: d01 > 0 && validSig == 0f ? 1f : 0f,
                validSignature: validSig,
                filesPerMinute: Range(rng, 35f, 260f),
                trustedUsb: Chance(rng, 0.45) ? 1f : 0f);
        }),

        // Profil Normal 4 — Clé USB de confiance (label 0, scenario null) :
        // trusted_usb majoritairement à 1, parfois 1 finding D07 bénin ou lecture/copie de quelques fichiers.
        new IncidentProfile("Normal_CleUsbConfiance", ProfileKind.StandardNormal, null, rng =>
        {
            var d01 = MaybeCount(rng, 0.25, 1, 2);
            var validSig = d01 > 0 && Chance(rng, 0.80) ? 1f : 0f;
            return MakeMap(
                d01: d01,
                d07: MaybeCount(rng, 0.35, 1, 2),
                d08: MaybeCount(rng, 0.10, 1, 1),
                maxSeverity: rng.Next(0, 2),
                maxConfidence: Range(rng, 0.15f, 0.70f),
                unsignedFile: d01 > 0 && validSig == 0f ? 1f : 0f,
                validSignature: validSig,
                filesPerMinute: Chance(rng, 0.40) ? Range(rng, 1f, 30f) : 0f,
                trustedUsb: Chance(rng, 0.90) ? 1f : 0f);
        })
    ];

    private static IReadOnlyList<IncidentProfile> BuildHardNormalProfiles() =>
    [
        // Profil Normal Difficile 1 — Outil de développement non signé téléchargé d'Internet (label 0) :
        // Recouvre fortement S1 et S2 : D01 (1..4), non signé, Zone.Identifier présent, D02/D03/D09 possibles,
        // gravité typiquement 2..3 (et rarement 4 sur un faux positif heuristique).
        new IncidentProfile("NormalDifficile_OutilDevNonSigne", ProfileKind.HardNormal, null, rng =>
        {
            var d01 = rng.Next(1, 5);
            var d02 = MaybeCount(rng, 0.45, 1, 2);
            var d03 = MaybeCount(rng, 0.45, 1, 2);
            var d09 = MaybeCount(rng, 0.40, 1, 2);
            var unsignedFlag = Chance(rng, 0.90) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: d02,
                d03: d03,
                d05: MaybeCount(rng, 0.12, 1, 2),
                d08: MaybeCount(rng, 0.20, 1, 2),
                d09: d09,
                maxSeverity: Chance(rng, 0.08) ? 4 : rng.Next(1, 4),
                maxConfidence: Range(rng, 0.42f, 0.94f),
                fromInternet: Chance(rng, 0.85) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: (d03 > 0 || d09 > 0) && Chance(rng, 0.65) ? 1f : 0f,
                validSignature: unsignedFlag == 0f ? 1f : 0f,
                filesPerMinute: Chance(rng, 0.45) ? Range(rng, 2f, 40f) : 0f);
        }),

        // Profil Normal Difficile 2 — Application légitime écrivant beaucoup dans le profil utilisateur (label 0) :
        // Recouvre S3 : D02 (1..3), D06 (1..3), files_per_minute 40..280, gravité 2..3 (occasionnellement 4).
        new IncidentProfile("NormalDifficile_AppEcritureProfil", ProfileKind.HardNormal, null, rng =>
        {
            var d01 = MaybeCount(rng, 0.55, 1, 2);
            var d02 = rng.Next(1, 4);
            var d06 = rng.Next(1, 4);
            var unsignedFlag = d01 > 0 && Chance(rng, 0.55) ? 1f : 0f;

            return MakeMap(
                d01: d01,
                d02: d02,
                d03: MaybeCount(rng, 0.25, 1, 2),
                d06: d06,
                d08: MaybeCount(rng, 0.15, 1, 2),
                d09: MaybeCount(rng, 0.20, 1, 1),
                maxSeverity: Chance(rng, 0.08) ? 4 : rng.Next(2, 4),
                maxConfidence: Range(rng, 0.45f, 0.92f),
                fromInternet: d01 > 0 && Chance(rng, 0.30) ? 1f : 0f,
                unsignedFile: unsignedFlag,
                networkOrBadIp: MaybeCount(rng, 0.35, 1, 1),
                validSignature: d01 > 0 && unsignedFlag == 0f ? 1f : 0f,
                filesPerMinute: Range(rng, 40f, 280f));
        }),

        // Profil Normal Difficile 3 — Script d'administration (emplacement à risque sans malveillance, label 0) :
        // Recouvre S1/S2/S5 : script non signé en Temp/Users modifiant registre/démarrage et ouvrant réseau.
        new IncidentProfile("NormalDifficile_ScriptAdmin", ProfileKind.HardNormal, null, rng =>
        {
            var d01 = rng.Next(1, 4);
            var d02 = rng.Next(1, 4);
            var d03 = MaybeCount(rng, 0.35, 1, 2);
            var d04 = MaybeCount(rng, 0.12, 1, 2);
            var d05 = MaybeCount(rng, 0.12, 1, 2);
            var d09 = MaybeCount(rng, 0.25, 1, 1);

            return MakeMap(
                d01: d01,
                d02: d02,
                d03: d03,
                d04: d04,
                d05: d05,
                d08: MaybeCount(rng, 0.20, 1, 2),
                d09: d09,
                maxSeverity: Chance(rng, 0.08) ? 4 : rng.Next(2, 4),
                maxConfidence: Range(rng, 0.45f, 0.92f),
                fromInternet: Chance(rng, 0.40) ? 1f : 0f,
                unsignedFile: Chance(rng, 0.85) ? 1f : 0f,
                networkOrBadIp: (d03 > 0 || d09 > 0) && Chance(rng, 0.60) ? 1f : 0f,
                validSignature: 0f,
                filesPerMinute: Chance(rng, 0.35) ? Range(rng, 2f, 40f) : 0f);
        })
    ];

    private static Dictionary<string, float> MakeMap(
        int d01 = 0,
        int d02 = 0,
        int d03 = 0,
        int d04 = 0,
        int d05 = 0,
        int d06 = 0,
        int d07 = 0,
        int d08 = 0,
        int d09 = 0,
        int maxSeverity = 0,
        float maxConfidence = 0f,
        float fromInternet = 0f,
        float unsignedFile = 0f,
        float networkOrBadIp = 0f,
        float validSignature = 0f,
        float filesPerMinute = 0f,
        float trustedUsb = 0f) =>
        new(StringComparer.Ordinal)
        {
            ["findings_d01"] = d01,
            ["findings_d02"] = d02,
            ["findings_d03"] = d03,
            ["findings_d04"] = d04,
            ["findings_d05"] = d05,
            ["findings_d06"] = d06,
            ["findings_d07"] = d07,
            ["findings_d08"] = d08,
            ["findings_d09"] = d09,
            ["distinct_modules"] = 0f, // calculé dans EnforceConsistency
            ["max_severity"] = maxSeverity,
            ["max_confidence"] = maxConfidence,
            ["has_from_internet"] = fromInternet,
            ["has_unsigned"] = unsignedFile,
            ["has_network_or_bad_ip"] = networkOrBadIp,
            ["has_valid_signature"] = validSignature,
            ["files_per_minute"] = filesPerMinute,
            ["trusted_usb"] = trustedUsb,
        };

    private static bool Chance(Random rng, double probability) => rng.NextDouble() < probability;

    private static int MaybeCount(Random rng, double probability, int minInclusive, int maxInclusive) =>
        Chance(rng, probability) ? rng.Next(minInclusive, maxInclusive + 1) : 0;

    private static float Range(Random rng, float min, float max) =>
        min + (float)rng.NextDouble() * (max - min);
}

namespace JArvIs.Learning.Dataset;

/// <summary>Options de génération du jeu d'apprentissage synthétique.</summary>
public sealed record DatasetOptions(
    int TotalExamples = 500,
    int Seed = 42,
    double ThreatRatio = 0.5,
    double GoldFraction = 0.2,
    double HardNormalRatio = 0.30,
    string? OutputDirectory = null);

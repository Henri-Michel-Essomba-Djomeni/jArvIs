namespace JArvIs.Learning.Dataset;

/// <summary>Résumé statistique d'une génération de jeu de données synthétique.</summary>
public sealed record DatasetSummary(
    int Seed,
    string TrainFilePath,
    string GoldFilePath,
    int TotalGenerated,
    int TrainCount,
    int GoldCount,
    int PreservedRealCount,
    int TrainThreatCount,
    int TrainNormalCount,
    int GoldThreatCount,
    int GoldNormalCount,
    int HardNormalCount,
    bool GoldCreated,
    IReadOnlyDictionary<string, int> CountsByProfile,
    IReadOnlyDictionary<string, int> CountsByScenario,
    IReadOnlyDictionary<string, int> TrainCountsByScenario);

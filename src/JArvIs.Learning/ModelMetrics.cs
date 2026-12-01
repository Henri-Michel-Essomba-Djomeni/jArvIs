namespace JArvIs.Learning;

/// <summary>Chiffres mesurés sur le jeu « or ». On les affiche tels quels, y compris les mauvais.</summary>
public sealed record ModelMetrics(
    string Algorithm, double Accuracy, double Precision, double Recall, double Auc,
    int TruePositives, int FalsePositives, int TrueNegatives, int FalseNegatives,
    int TrainCount, int GoldCount);

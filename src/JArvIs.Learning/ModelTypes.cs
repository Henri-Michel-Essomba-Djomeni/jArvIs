using Microsoft.ML.Data;

namespace JArvIs.Learning;

/// <summary>Ligne d'entrée ML.NET.</summary>
public sealed class ModelInput
{
    [VectorType(FeatureSchema.Count)]
    public float[] Features { get; set; } = new float[FeatureSchema.Count];

    public bool Label { get; set; }
}

/// <summary>Sortie ML.NET : Probability est la probabilité que l'incident soit une vraie menace.</summary>
public sealed class ModelPrediction
{
    public bool PredictedLabel { get; set; }
    public float Probability { get; set; }
    public float Score { get; set; }
}

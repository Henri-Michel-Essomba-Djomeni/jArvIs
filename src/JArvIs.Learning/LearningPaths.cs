using JArvIs.Core.Paths;

namespace JArvIs.Learning;

/// <summary>Emplacements des données d'apprentissage (v1.1, 14.2) ; JArvIsPaths (Pilier A) reste inchangé.</summary>
public static class LearningPaths
{
    public static string Data(JArvIsPaths paths) => Path.Combine(paths.Root, "data");
    public static string Models(JArvIsPaths paths) => Path.Combine(paths.Root, "models");
    public static string TrainFile(JArvIsPaths paths) => Path.Combine(Data(paths), "train.jsonl");
    public static string GoldFile(JArvIsPaths paths) => Path.Combine(Data(paths), "gold.jsonl");

    /// <summary>Modèle actif chargé par MlScoreAdjuster. T30 y copiera la version acceptée (risk.v&lt;N&gt;.zip).</summary>
    public static string ActiveModel(JArvIsPaths paths) => Path.Combine(Models(paths), "risk.zip");
}

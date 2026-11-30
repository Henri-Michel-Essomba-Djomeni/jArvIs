using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.ML;

namespace JArvIs.Learning;

/// <summary>
/// Ajuste le score de -15 à +15 avec la probabilité de menace du modèle entraîné. Renvoie 0 si le modèle est
/// absent ou illisible : le modèle nuance, il ne bloque jamais le service.
/// </summary>
public sealed class MlScoreAdjuster : IScoreAdjuster
{
    public const int MaxAdjustment = 15;

    private readonly string _modelPath;
    private readonly Func<IEnumerable<Guid>, IReadOnlyList<SecurityEvent>>? _eventLookup;
    private readonly ILogger? _logger;
    private readonly MLContext _ml = new(seed: 42);
    private readonly object _gate = new();
    private PredictionEngine<ModelInput, ModelPrediction>? _engine;

    /// <param name="eventLookup">Retrouve les événements d'un incident (RecentEvents.GetMany) ; sans lui, les caractéristiques
    /// issues des événements (fichiers par minute, USB de confiance) valent 0.</param>
    public MlScoreAdjuster(string modelPath,
        Func<IEnumerable<Guid>, IReadOnlyList<SecurityEvent>>? eventLookup = null, ILogger? logger = null)
    {
        _modelPath = modelPath;
        _eventLookup = eventLookup;
        _logger = logger;
        Reload();
    }

    public bool HasModel
    {
        get { lock (_gate) return _engine is not null; }
    }

    /// <summary>(Re)charge le modèle depuis le disque, par exemple après un réentraînement accepté.</summary>
    public void Reload()
    {
        PredictionEngine<ModelInput, ModelPrediction>? engine = null;
        if (File.Exists(_modelPath))
        {
            try
            {
                var model = _ml.Model.Load(_modelPath, out _);
                engine = _ml.Model.CreatePredictionEngine<ModelInput, ModelPrediction>(model);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Modèle de risque illisible ({Path}) : aucun ajustement.", _modelPath);
            }
        }

        lock (_gate) _engine = engine;
    }

    public int Adjust(Incident incident, IReadOnlyList<Finding> findings, int currentScore)
    {
        var events = _eventLookup?.Invoke(incident.EventIds);
        var features = FeatureExtractor.Extract(findings, events);

        lock (_gate)
        {
            if (_engine is null) return 0;
            try
            {
                var p = _engine.Predict(new ModelInput { Features = features }).Probability;
                return ToAdjustment(p);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Prédiction impossible : aucun ajustement.");
                return 0;
            }
        }
    }

    /// <summary>round((p - 0.5) x 30), borné à [-15, +15] ; une probabilité invalide donne 0.</summary>
    public static int ToAdjustment(double probability)
    {
        if (double.IsNaN(probability) || double.IsInfinity(probability)) return 0;
        var raw = (int)Math.Round((probability - 0.5) * 30, MidpointRounding.AwayFromZero);
        return Math.Clamp(raw, -MaxAdjustment, MaxAdjustment);
    }
}

using System.Globalization;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Learning;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
    {
        PrintHelp();
        return 0;
    }

    var options = ParseOptions(args.Skip(1).ToArray());
    var paths = new JArvIsPaths(options.GetValueOrDefault("root"));
    var registry = new ModelRegistry(LearningPaths.Models(paths));

    try
    {
        switch (args[0])
        {
            case "generate":
            {
                var seed = 42;
                if (options.TryGetValue("seed", out var seedRaw) &&
                    !int.TryParse(seedRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                {
                    Console.Error.WriteLine($"Option --seed invalide : '{seedRaw}' (entier attendu).");
                    return 1;
                }

                var total = 500;
                if (options.TryGetValue("total", out var totalRaw) &&
                    !int.TryParse(totalRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out total))
                {
                    Console.Error.WriteLine($"Option --total invalide : '{totalRaw}' (entier attendu).");
                    return 1;
                }

                var summary = new DatasetGenerator().Generate(
                    new JArvIs.Learning.Dataset.DatasetOptions(TotalExamples: total, Seed: seed),
                    paths);

                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Jeu généré (graine {summary.Seed}) : {summary.TrainCount} train ({summary.TrainThreatCount} menaces, " +
                    $"{summary.TrainNormalCount} normaux dont {summary.PreservedRealCount} réels), {summary.GoldCount} or " +
                    $"({summary.GoldThreatCount} menaces, {summary.GoldNormalCount} normaux) " +
                    $"[{(summary.GoldCreated ? "nouveau jeu or" : "jeu or conservé")}]."));
                Console.WriteLine(
                    $"Scénarios (train) : {string.Join(", ", summary.TrainCountsByScenario.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"))}");
                Console.WriteLine($"Fichiers : {summary.TrainFilePath} | {summary.GoldFilePath}");
                return 0;
            }

            case "label":
                return await LabelAsync(paths, options);

            case "train":
                return Train(paths, registry);

            case "evaluate":
                return Evaluate(paths, registry);

            case "history":
                return History(registry);

            case "rollback":
                Console.WriteLine($"Retour au modèle v{registry.Rollback()}. Redémarrer le service (ou Réentraîner dans l'interface) pour le recharger.");
                return 0;

            default:
                Console.Error.WriteLine($"Commande inconnue : {args[0]}");
                PrintHelp();
                return 1;
        }
    }
    catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or FileNotFoundException or ArgumentException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

static int Train(JArvIsPaths paths, ModelRegistry registry)
{
    var train = ExampleFile.Read(RequireFile(LearningPaths.TrainFile(paths)));
    var gold = ExampleFile.Read(RequireFile(LearningPaths.GoldFile(paths)));
    var config = LearningConfig.Load(Path.Combine(paths.Config, "learning.json"));

    var result = new ModelTrainingService().Run(train, gold, registry, config, DateTimeOffset.UtcNow);

    Console.WriteLine($"Exemples : {train.Count} ({result.Report.RealExamples} réels), jeu or : {gold.Count}");
    foreach (var m in result.Report.Algorithms) PrintMetrics(m);

    if (result.Report.Scenarios.Count > 0)
    {
        Console.WriteLine("Validation par scénario jamais vu :");
        foreach (var s in result.Report.Scenarios)
            Console.WriteLine(s.Auc is null
                ? $"  {s.Scenario} : non mesurable ({s.Remark})"
                : $"  {s.Scenario} : AUC {s.Auc:F3}, rappel {s.Recall:F3} ({s.Examples} exemples)");
    }

    Console.WriteLine(result.Message);
    return result.Accepted ? 0 : 2;
}

static int Evaluate(JArvIsPaths paths, ModelRegistry registry)
{
    var gold = ExampleFile.Read(RequireFile(LearningPaths.GoldFile(paths)));
    if (!File.Exists(registry.ActiveModelPath))
        throw new FileNotFoundException($"Aucun modèle actif : {registry.ActiveModelPath} (lancer d'abord : train).");

    PrintMetrics(new RiskModelTrainer().EvaluateModel(registry.ActiveModelPath, gold));
    return 0;
}

static int History(ModelRegistry registry)
{
    var history = registry.ReadHistory();
    if (history.Count == 0)
    {
        Console.WriteLine("Aucun entraînement enregistré.");
        return 0;
    }

    foreach (var h in history)
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"v{h.Version}  {h.Date:yyyy-MM-dd HH:mm}  {h.Algorithm}  {h.Examples} exemples ({h.RealExamples} réels)  " +
            $"AUC {h.Auc:F3}  FP {h.FalsePositives}  FN {h.FalseNegatives}  {(h.Accepted ? "accepté" : "refusé")}"));
    return 0;
}

static async Task<int> LabelAsync(JArvIsPaths paths, Dictionary<string, string> options)
{
    if (!options.TryGetValue("incident", out var incident) || !Guid.TryParse(incident, out var incidentId))
        throw new ArgumentException("Utilisation : label --incident <guid> --verdict confirmed_threat|false_positive");
    if (!options.TryGetValue("verdict", out var verdict))
        throw new ArgumentException("Utilisation : label --incident <guid> --verdict confirmed_threat|false_positive");

    FeedbackVerdict.EnsureValid(verdict);

    var repository = new FeedbackRepository(new Database(paths));
    await repository.AddAsync(new FeedbackEntry(Guid.NewGuid(), incidentId, DateTimeOffset.UtcNow, verdict, "ModelTrainer label"),
        CancellationToken.None);

    Console.WriteLine($"Verdict enregistré : {verdict} pour l'incident {incidentId}.");
    return 0;
}

static string RequireFile(string path)
{
    if (!File.Exists(path))
        throw new FileNotFoundException($"Fichier introuvable : {path} (il est produit par la commande generate, tâche T36).");
    return path;
}

static void PrintMetrics(ModelMetrics m) =>
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{m.Algorithm} : AUC {m.Auc:F3}, exactitude {m.Accuracy:F3}, précision {m.Precision:F3}, rappel {m.Recall:F3}, " +
        $"faux positifs {m.FalsePositives}, faux négatifs {m.FalseNegatives}"));

static Dictionary<string, string> ParseOptions(string[] args)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i + 1 < args.Length; i++)
        if (args[i].StartsWith("--", StringComparison.Ordinal))
            result[args[i][2..]] = args[++i];
    return result;
}

static void PrintHelp() => Console.WriteLine("""
    ModelTrainer : entraînement du modèle de risque jArvIs

      generate [--seed <n>] [--total <n>]        génère train.jsonl et gold.jsonl (défaut : graine 42, 500)
      label --incident <guid> --verdict <v>      v = confirmed_threat ou false_positive
      train                                      entraîne, mesure, accepte ou refuse le modèle
      evaluate                                   mesure le modèle actif sur gold.jsonl
      history                                    historique des entraînements
      rollback                                   revient à la version acceptée précédente

    Option commune : --root <dossier>   (par défaut %ProgramData%\jArvIs)
    """);

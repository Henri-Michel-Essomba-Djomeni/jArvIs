using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Une ligne de metrics.history.jsonl.</summary>
public sealed record HistoryRow(
    string DateText, int Version, string Algorithm, int Examples, int RealExamples,
    string AucText, int FalsePositives, int FalseNegatives, bool Accepted)
{
    public string AcceptedText => Accepted ? "Accepté" : "Refusé";
}

/// <summary>Résultat de la validation « scénario jamais vu » (14.5.4).</summary>
public sealed record ScenarioRow(string Scenario, int Examples, string AucText, string RecallText, string Remark);

public sealed partial class LearningViewModel : PageViewModel
{
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RetrainTimeout = TimeSpan.FromSeconds(180);

    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _refreshing;

    public ObservableCollection<HistoryRow> History { get; } = new();
    public ObservableCollection<ScenarioRow> Scenarios { get; } = new();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRetrain))]
    private bool _isConnected;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRetrain))]
    private bool _isTraining;

    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _feedbackText = "";
    [ObservableProperty] private string _activeText = "Aucun modèle actif";
    [ObservableProperty] private string? _metricsText;
    [ObservableProperty] private string? _examplesText;
    [ObservableProperty] private string? _retrainMessage;

    public bool CanRetrain => IsConnected && !IsTraining;
    public bool HasNoHistory => History.Count == 0;

    public LearningViewModel(IpcClient ipc) : base("Apprentissage")
    {
        _ipc = ipc;
        IsConnected = ipc.IsConnected;

        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(async () =>
            {
                IsConnected = connected;
                if (connected) await RefreshAsync();
            });

        _poll.Tick += async (_, _) =>
        {
            if (IsTraining) await RefreshAsync();
            else _poll.Stop();
        };
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_refreshing || !_ipc.IsConnected) return;
        _refreshing = true;
        try
        {
            Show(await _ipc.RequestAsync("GetLearningStatus", null, StatusTimeout));
        }
        catch (IpcException ex)
        {
            ErrorMessage = ex.Code == "unknown_type"
                ? "Le service ne connaît pas l'apprentissage (message GetLearningStatus absent de ce service)."
                : $"Le service a refusé la demande ({ex.Code}).";
        }
        catch (TimeoutException) { ErrorMessage = "Le service n'a pas répondu à temps."; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            ErrorMessage = "Service injoignable.";
        }
        finally
        {
            _refreshing = false;
        }
    }

    [RelayCommand]
    private async Task RetrainAsync()
    {
        if (IsTraining) return;
        RetrainMessage = "Demande de réentraînement envoyée…";
        try
        {
            var answer = await _ipc.RequestAsync("RetrainModel", null, RetrainTimeout);

            var message = Text(answer, "message");
            var started = Bool(answer, "started");
            RetrainMessage = message ?? (started ? "Réentraînement lancé." : "Réentraînement terminé.");

            if (started)
            {
                IsTraining = true;
                _poll.Start();
            }
            await RefreshAsync();
        }
        catch (IpcException ex)
        {
            RetrainMessage = ex.Code switch
            {
                "admin_required" => "Le réentraînement demande les droits administrateur.",
                "unknown_type" => "Le service ne connaît pas le réentraînement (message RetrainModel absent de ce service).",
                _ => $"Le service a refusé la demande ({ex.Code})."
            };
        }
        catch (TimeoutException) { RetrainMessage = "Le service n'a pas répondu à temps."; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            RetrainMessage = "Service injoignable.";
        }
    }

    private void Show(JsonElement status)
    {
        if (status.ValueKind != JsonValueKind.Object)
        {
            ErrorMessage = "Réponse inattendue du service.";
            return;
        }
        ErrorMessage = null;

        FeedbackText = $"{Int(status, "feedbackCount")} verdict(s) donné(s) (confirmations et refus)";

        IsTraining = Bool(status, "training");
        if (IsTraining && !_poll.IsEnabled) _poll.Start();
        if (!IsTraining) _poll.Stop();

        if (Text(status, "lastMessage") is { } last && !IsTraining) RetrainMessage = last;

        ShowActive(status);
        ShowHistory(status);
    }

    private void ShowActive(JsonElement status)
    {
        Scenarios.Clear();

        if (!status.TryGetProperty("active", out var active) || active.ValueKind != JsonValueKind.Object)
        {
            ActiveText = "Aucun modèle actif";
            MetricsText = null;
            ExamplesText = null;
            return;
        }

        var best = active.TryGetProperty("best", out var b) && b.ValueKind == JsonValueKind.Object ? b : default;

        ActiveText = $"Modèle actif : version {Int(active, "version")} ({Text(best, "algorithm") ?? "algorithme inconnu"})";
        MetricsText = $"AUC {Number(best, "auc")} · exactitude {Number(best, "accuracy")} · précision {Number(best, "precision")} " +
                      $"· rappel {Number(best, "recall")} · faux positifs {Int(best, "falsePositives")} · faux négatifs {Int(best, "falseNegatives")}";

        var synthetic = Int(active, "syntheticExamples");
        var real = Int(active, "realExamples");
        ExamplesText = $"Entraîné sur {synthetic + real} exemples, dont {real} réels et {synthetic} synthétiques";

        if (active.TryGetProperty("scenarios", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
                Scenarios.Add(new ScenarioRow(
                    Text(item, "scenario") ?? "?", Int(item, "examples"),
                    Number(item, "auc"), Number(item, "recall"), Text(item, "remark") ?? ""));
        }
    }

    private void ShowHistory(JsonElement status)
    {
        History.Clear();

        if (status.TryGetProperty("history", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            var rows = list.EnumerateArray().Select(item => new HistoryRow(
                    Text(item, "date") is { } d && DateTimeOffset.TryParse(d, out var date)
                        ? date.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "?",
                    Int(item, "version"), Text(item, "algorithm") ?? "?", Int(item, "examples"),
                    Int(item, "realExamples"), Number(item, "auc"), Int(item, "falsePositives"),
                    Int(item, "falseNegatives"), Bool(item, "accepted")))
                .OrderByDescending(r => r.Version);

            foreach (var row in rows) History.Add(row);
        }
        OnPropertyChanged(nameof(HasNoHistory));
    }

    // ---- Aides de lecture : un champ absent donne une valeur neutre, jamais une exception ----

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) &&
        v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    private static string Number(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble().ToString("F3") : "n/d";
}
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Un incident dans la liste du tableau de bord (réponse de GetIncidents, annexe F).</summary>
public sealed record DashIncidentDto(
    Guid Id, DateTimeOffset UpdatedAt, string Status, int RiskScore, string? SubjectPath)
{
    public string Title => string.IsNullOrEmpty(SubjectPath) ? "Incident" : Path.GetFileName(SubjectPath);
    public string UpdatedText => UpdatedAt.ToLocalTime().ToString("dd/MM HH:mm");
    public string Level => LevelOf(RiskScore);

    /// <summary>Tranches du dossier : 0 à 39 faible, 40 à 69 moyen, 70 à 100 élevé.</summary>
    public static string LevelOf(int score) => score >= 70 ? "High" : score >= 40 ? "Medium" : "Low";
}

/// <summary>Réponse de GetModules : un module et son interrupteur.</summary>
public sealed record ModuleStateDto(string Code, bool Enabled);

/// <summary>Un module affiché dans la grille. Enabled est null si le service ne l'a pas dit.</summary>
public sealed record ModuleRow(string Code, string Name, bool? Enabled);

public sealed partial class DashboardViewModel : PageViewModel
{
    private static readonly (string Code, string Name)[] AllModules =
    {
        ("D01", "Malwares"), ("D02", "Comportement"), ("D03", "Réseau"), ("D04", "E-mails"),
        ("D05", "Web"), ("D06", "Ransomware"), ("D07", "USB"), ("D08", "Audit"),
        ("D09", "Réputation"), ("D10", "Réponse"), ("D11", "Assistant"), ("D12", "Récupération")
    };

    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private bool _refreshing;

    public ObservableCollection<DashIncidentDto> Recent { get; } = new();
    public ObservableCollection<ModuleRow> Modules { get; } = new();

    [ObservableProperty] private string _stateText = "Connexion au service…";
    [ObservableProperty] private string _stateLevel = "Unknown";    // Low, Medium, High ou Unknown
    [ObservableProperty] private int _lastScore;
    [ObservableProperty] private string _lastLevel = "Unknown";
    [ObservableProperty] private string _lastScoreText = "Aucun incident";
    [ObservableProperty] private int _openIncidents;
    [ObservableProperty] private long _eventsProcessed;
    [ObservableProperty] private long _droppedEvents;
    [ObservableProperty] private int _quarantinedFiles;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isConnected;

    public DashboardViewModel(IpcClient ipc) : base("Tableau de bord")
    {
        _ipc = ipc;
        IsConnected = ipc.IsConnected;
        BuildModules(null);

        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(async () =>
            {
                IsConnected = connected;
                if (connected) await RefreshAsync();
                else
                {
                    StateText = "Service injoignable";
                    StateLevel = "Unknown";
                }
            });

        _ipc.NotificationReceived += (type, _) =>
        {
            if (type is "IncidentOpened" or "IncidentUpdated" or "StatusChanged" or "ActionExecuted")
                Application.Current.Dispatcher.BeginInvoke(async () => await RefreshAsync());
        };

        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
    }

    public async Task RefreshAsync()
    {
        if (_refreshing || !_ipc.IsConnected) return;
        _refreshing = true;
        try
        {
            var status = await _ipc.RequestAsync<StatusDto>("GetStatus");
            var incidents = await TryAsync<List<DashIncidentDto>>("GetIncidents", new { limit = 100 });
            var quarantine = await TryAsync<List<JsonElement>>("GetQuarantine", new { includeRestored = false });
            var modules = await TryAsync<List<ModuleStateDto>>("GetModules");

            if (status is not null)
            {
                EventsProcessed = status.EventsProcessed;
                DroppedEvents = status.DroppedEvents;
            }
            QuarantinedFiles = quarantine?.Count ?? 0;
            BuildModules(modules);
            ApplyIncidents(incidents);
            ErrorMessage = null;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible d'actualiser le tableau de bord ({ex.Message}).";
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>Une demande secondaire qui échoue (message pas encore géré par le service) ne bloque pas l'écran.</summary>
    private async Task<T?> TryAsync<T>(string type, object? payload = null)
    {
        try { return await _ipc.RequestAsync<T>(type, payload); }
        catch (IpcException) { return default; }
    }

    private void ApplyIncidents(List<DashIncidentDto>? incidents)
    {
        if (incidents is null)
        {
            StateText = "État indisponible";
            StateLevel = "Unknown";
            return;
        }

        var active = incidents.Where(i => i.Status is "open" or "pending").ToList();
        OpenIncidents = active.Count;

        var stateScore = active.Select(i => i.RiskScore).DefaultIfEmpty(0).Max();
        StateLevel = DashIncidentDto.LevelOf(stateScore);
        StateText = StateLevel switch { "High" => "Menace", "Medium" => "Attention", _ => "Protégé" };

        var ordered = incidents.OrderByDescending(i => i.UpdatedAt).ToList();
        var last = ordered.FirstOrDefault();
        LastScore = last?.RiskScore ?? 0;
        LastLevel = last is null ? "Unknown" : last.Level;
        LastScoreText = last is null ? "Aucun incident" : $"{last.RiskScore} / 100 · {last.Title}";

        Recent.Clear();
        foreach (var incident in ordered.Take(5)) Recent.Add(incident);
    }

    /// <summary>Les 12 modules du dossier. Un module absent de la réponse est activé (dossier 9.3).</summary>
    private void BuildModules(List<ModuleStateDto>? states)
    {
        Modules.Clear();
        foreach (var (code, name) in AllModules)
        {
            bool? enabled = states is null
                ? null
                : states.FirstOrDefault(s => s.Code == code)?.Enabled ?? true;
            Modules.Add(new ModuleRow(code, name, enabled));
        }
    }
}
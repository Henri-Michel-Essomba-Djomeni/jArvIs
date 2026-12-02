using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

public sealed partial class IncidentsViewModel : PageViewModel
{
    private readonly IpcClient _ipc;
    private readonly Action<Action> _post;      // exécute une action sur le thread de l'interface
    private readonly TimeSpan _throttleDelay;   // 1 s dans l'application, plus court dans les tests
    private int _refreshScheduled;
    private List<IncidentRowDto> _all = new();

    public ObservableCollection<IncidentRowDto> Incidents { get; } = new();

    public IReadOnlyList<string> Filters { get; } = new[]
    {
        "Tous", "Élevé (70 et plus)", "Moyen (40 à 69)", "Faible (moins de 40)"
    };

    /// <summary>Demande confirmation avant d'arrêter un processus. Remplaçable dans les tests.</summary>
    public Func<string, bool> ConfirmTerminate { get; set; } = message =>
        MessageBox.Show(message, "jArvIs : confirmation", MessageBoxButton.YesNo, MessageBoxImage.Warning)
        == MessageBoxResult.Yes;

    // NOUVEAU : appelée quand l'utilisateur clique « Demander à l'assistant ».
    // Le ShellViewModel la branche pour ouvrir l'écran Assistant. Reste null dans les tests.
    public Action<Guid>? AskAssistantRequested { get; set; }

    [ObservableProperty] private string _selectedFilter = "Tous";

    // NOUVEAU : NotifyCanExecuteChangedFor, pour que le bouton s'active dès qu'un incident est choisi.
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AskAssistantCommand))]
    private IncidentRowDto? _selectedIncident;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApproveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefuseCommand))]
    [NotifyCanExecuteChangedFor(nameof(TerminateCommand))]
    private IncidentReportDto? _report;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty)), NotifyPropertyChangedFor(nameof(NoMatch))]
    private bool _isLoading;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty)), NotifyPropertyChangedFor(nameof(NoMatch))]
    private string? _errorMessage;

    [ObservableProperty] private string? _actionMessage;

    public bool IsEmpty => !IsLoading && ErrorMessage is null && _all.Count == 0;
    public bool NoMatch => !IsLoading && ErrorMessage is null && _all.Count > 0 && Incidents.Count == 0;

    public IncidentsViewModel(IpcClient ipc, Action<Action>? post = null, TimeSpan? throttleDelay = null)
        : base("Incidents")
    {
        _ipc = ipc;
        _post = post ?? (action => Application.Current.Dispatcher.BeginInvoke(action));
        _throttleDelay = throttleDelay ?? TimeSpan.FromSeconds(1);

        _ipc.ConnectionChanged += connected =>
        {
            if (connected) _post(() => _ = LoadAsync());
        };

        _ipc.NotificationReceived += (type, _) =>
        {
            if (type is "IncidentOpened" or "IncidentUpdated") ScheduleRefresh();
        };
    }

    /// <summary>Au plus une actualisation par délai (chapitre 26.1).</summary>
    private void ScheduleRefresh()
    {
        if (Interlocked.Exchange(ref _refreshScheduled, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(_throttleDelay);
            Interlocked.Exchange(ref _refreshScheduled, 0);
            _post(() => _ = LoadAsync());
        });
    }

    partial void OnSelectedIncidentChanged(IncidentRowDto? value)
    {
        ActionMessage = null;
        _ = LoadReportAsync(value);
    }

    partial void OnSelectedFilterChanged(string value) => ApplyFilter();

    public async Task LoadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var rows = await _ipc.RequestAsync<List<IncidentRowDto>>("GetIncidents", new { limit = 100 })
                       ?? new List<IncidentRowDto>();
            _all = rows.OrderByDescending(r => r.UpdatedAt).ToList();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible de charger les incidents ({ex.Message}).";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(NoMatch));
        }
    }

    private void ApplyFilter()
    {
        var keepId = SelectedIncident?.Id;
        Incidents.Clear();
        foreach (var r in _all.Where(Matches)) Incidents.Add(r);
        SelectedIncident = Incidents.FirstOrDefault(r => r.Id == keepId);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(NoMatch));
    }

    private bool Matches(IncidentRowDto r) => SelectedFilter switch
    {
        "Élevé (70 et plus)" => r.RiskScore >= 70,
        "Moyen (40 à 69)" => r.RiskScore is >= 40 and < 70,
        "Faible (moins de 40)" => r.RiskScore < 40,
        _ => true
    };

    private async Task LoadReportAsync(IncidentRowDto? row)
    {
        Report = null;
        if (row is null) return;
        try
        {
            var report = await _ipc.RequestAsync<IncidentReportDto>("GetIncidentReport", new { incidentId = row.Id });
            if (SelectedIncident?.Id == row.Id) Report = report;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible de charger le détail ({ex.Message}).";
        }
    }

    // ---- NOUVEAU : bouton « Demander à l'assistant » ----

    private bool CanAskAssistant() => SelectedIncident is not null;

    [RelayCommand(CanExecute = nameof(CanAskAssistant))]
    private void AskAssistant()
    {
        if (SelectedIncident is null) return;
        AskAssistantRequested?.Invoke(SelectedIncident.Id);
    }

    // ---- Décisions de l'utilisateur (UserDecision, annexe F) ----

    private bool CanDecide() => Report is not null;
    private bool CanTerminate() => Report?.Incident.SubjectProcessId is not null;

    [RelayCommand(CanExecute = nameof(CanDecide))]
    private Task ApproveAsync() => SendDecisionAsync(approved: true, terminateProcess: false);

    [RelayCommand(CanExecute = nameof(CanDecide))]
    private Task RefuseAsync() => SendDecisionAsync(approved: false, terminateProcess: false);

    [RelayCommand(CanExecute = nameof(CanTerminate))]
    private async Task TerminateAsync()
    {
        var pid = Report?.Incident.SubjectProcessId;
        var ok = ConfirmTerminate(
            $"Arrêter définitivement le processus {pid} et ses processus enfants ?\n" +
            "Cette action ne peut pas être annulée.");
        if (!ok) return; // pas de confirmation : rien n'est envoyé
        await SendDecisionAsync(approved: true, terminateProcess: true);
    }

    private async Task SendDecisionAsync(bool approved, bool terminateProcess)
    {
        if (SelectedIncident is null) return;
        var incidentId = SelectedIncident.Id;
        try
        {
            var results = await _ipc.RequestAsync<List<ActionResultDto>>("UserDecision",
                new { incidentId, approved, terminateProcess });

            var message = results is { Count: > 0 }
                ? string.Join(" · ", results.Select(r => r.Message))
                : approved ? "Décision enregistrée." : "Refus enregistré.";

            await LoadAsync();        // le statut a changé ; ce rechargement efface ActionMessage
            ActionMessage = message;  // donc on le pose après
        }
        catch (Exception ex)
        {
            ActionMessage = $"La décision n'a pas pu être envoyée ({ex.Message}).";
        }
    }
}
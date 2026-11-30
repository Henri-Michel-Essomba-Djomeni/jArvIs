using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

public sealed partial class IncidentsViewModel : PageViewModel
{
    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _throttle = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _dirty;

    public ObservableCollection<IncidentRowDto> Incidents { get; } = new();

    /// <summary>Demande confirmation avant d'arrêter un processus. Remplaçable dans les tests.</summary>
    public Func<string, bool> ConfirmTerminate { get; set; } = message =>
        MessageBox.Show(message, "jArvIs : confirmation", MessageBoxButton.YesNo, MessageBoxImage.Warning)
        == MessageBoxResult.Yes;

    [ObservableProperty] private IncidentRowDto? _selectedIncident;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApproveCommand), nameof(RefuseCommand), nameof(TerminateCommand))]
    private IncidentReportDto? _report;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))] private bool _isLoading;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))] private string? _errorMessage;
    [ObservableProperty] private string? _actionMessage;

    public bool IsEmpty => !IsLoading && ErrorMessage is null && Incidents.Count == 0;

    public IncidentsViewModel(IpcClient ipc) : base("Incidents")
    {
        _ipc = ipc;

        _ipc.ConnectionChanged += connected =>
        {
            if (connected)
                Application.Current.Dispatcher.BeginInvoke(async () => await LoadAsync());
        };

        // Au plus une actualisation par seconde (chapitre 26.1).
        _ipc.NotificationReceived += (type, _) =>
        {
            if (type is "IncidentOpened" or "IncidentUpdated")
                Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    _dirty = true;
                    if (!_throttle.IsEnabled) _throttle.Start();
                });
        };

        _throttle.Tick += async (_, _) =>
        {
            _throttle.Stop();
            if (!_dirty) return;
            _dirty = false;
            await LoadAsync();
        };
    }

    partial void OnSelectedIncidentChanged(IncidentRowDto? value)
    {
        ActionMessage = null;
        _ = LoadReportAsync(value);
    }

    public async Task LoadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var rows = await _ipc.RequestAsync<List<IncidentRowDto>>("GetIncidents", new { limit = 100 })
                       ?? new List<IncidentRowDto>();
            var keepId = SelectedIncident?.Id;
            Incidents.Clear();
            foreach (var r in rows.OrderByDescending(r => r.UpdatedAt)) Incidents.Add(r);
            SelectedIncident = Incidents.FirstOrDefault(r => r.Id == keepId);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible de charger les incidents ({ex.Message}).";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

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

            ActionMessage = results is { Count: > 0 }
                ? string.Join(" · ", results.Select(r => r.Message))
                : approved ? "Décision enregistrée." : "Refus enregistré.";

            await LoadAsync(); // le statut a changé
        }
        catch (Exception ex)
        {
            ActionMessage = $"La décision n'a pas pu être envoyée ({ex.Message}).";
        }
    }
}
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Réponse de GetStatus (annexe F du dossier).</summary>
public sealed record StatusDto(string Version, DateTimeOffset StartedAt, long EventsProcessed, long DroppedEvents);

public sealed partial class ShellViewModel : ObservableObject
{
    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    public ObservableCollection<PageViewModel> Pages { get; }

    [ObservableProperty] private PageViewModel? _selectedPage;
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _statusText = "Connexion au service…";

    public ShellViewModel(IpcClient ipc)
    {
        _ipc = ipc;

        Pages = new ObservableCollection<PageViewModel>
        {
            new PlaceholderPageViewModel("Tableau de bord"),
            new IncidentsViewModel(ipc),
            new PlaceholderPageViewModel("Quarantaine"),
            new PlaceholderPageViewModel("Audit"),
            new ToolsViewModel(ipc),
            new PlaceholderPageViewModel("Assistant"),
            new PlaceholderPageViewModel("Récupération"),
            new PlaceholderPageViewModel("Paramètres")
        };
        SelectedPage = Pages[0];

        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(async () => await OnConnectionChangedAsync(connected));

        _timer.Tick += async (_, _) => await RefreshStatusAsync();
        _timer.Start();
        _ipc.Start();
    }

    private async Task OnConnectionChangedAsync(bool connected)
    {
        IsConnected = connected;
        if (connected) await RefreshStatusAsync();
        else StatusText = "Service injoignable";
    }

    private async Task RefreshStatusAsync()
    {
        if (!_ipc.IsConnected) return;
        try
        {
            var status = await _ipc.RequestAsync<StatusDto>("GetStatus");
            if (status is null) return;
            StatusText = $"Service connecté · v{status.Version} · {status.EventsProcessed} événements traités · {status.DroppedEvents} perdus";
        }
        catch (Exception)
        {
            // Coupure ou délai dépassé : ConnectionChanged mettra le texte à jour.
        }
    }
}
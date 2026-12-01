using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Un fichier isolé (réponse de GetQuarantine, annexe F). Les dates arrivent en UTC.</summary>
public sealed record QuarantineItemDto(
    Guid Id, string OriginalPath, string Sha256, DateTimeOffset QuarantinedAt, DateTimeOffset? RestoredAt)
{
    public string FileName => Path.GetFileName(OriginalPath);
    public string QuarantinedText => $"Isolé le {QuarantinedAt.ToLocalTime():dd/MM/yyyy HH:mm}";
    public bool CanRestore => RestoredAt is null;
    public string StatusText => RestoredAt is null
        ? QuarantinedText
        : $"Restauré le {RestoredAt.Value.ToLocalTime():dd/MM/yyyy HH:mm}";
}

public sealed partial class QuarantineViewModel : PageViewModel
{
    private readonly IpcClient _ipc;

    public ObservableCollection<QuarantineItemDto> Items { get; } = new();

    /// <summary>Demande confirmation avant de restaurer. Remplaçable dans les tests.</summary>
    public Func<string, bool> ConfirmRestore { get; set; } = message =>
        MessageBox.Show(message, "jArvIs : confirmation", MessageBoxButton.YesNo, MessageBoxImage.Warning)
        == MessageBoxResult.Yes;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))]
    private string? _errorMessage;

    [ObservableProperty] private string? _actionMessage;
    [ObservableProperty] private bool _showRestored;

    public bool IsEmpty => !IsLoading && ErrorMessage is null && Items.Count == 0;

    public QuarantineViewModel(IpcClient ipc) : base("Quarantaine")
    {
        _ipc = ipc;

        _ipc.ConnectionChanged += connected =>
        {
            if (connected) Application.Current.Dispatcher.BeginInvoke(async () => await LoadAsync());
        };

        // Une action du service (quarantaine automatique, par exemple) change la liste.
        _ipc.NotificationReceived += (type, _) =>
        {
            if (type == "ActionExecuted")
                Application.Current.Dispatcher.BeginInvoke(async () => await LoadAsync());
        };
    }

    partial void OnShowRestoredChanged(bool value) => _ = LoadAsync();

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var rows = await _ipc.RequestAsync<List<QuarantineItemDto>>(
                           "GetQuarantine", new { includeRestored = ShowRestored })
                       ?? new List<QuarantineItemDto>();

            Items.Clear();
            foreach (var row in rows.OrderByDescending(r => r.QuarantinedAt)) Items.Add(row);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible de charger la quarantaine ({ex.Message}).";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    private async Task RestoreAsync(QuarantineItemDto? item)
    {
        if (item is null || !item.CanRestore) return;

        if (!ConfirmRestore($"Restaurer « {item.FileName} » à son emplacement d'origine ?\n\n" +
                            "Le fichier avait été isolé parce qu'il a paru dangereux. L'action est journalisée."))
            return;

        ActionMessage = "Restauration en cours…";
        try
        {
            var result = await _ipc.RequestAsync("RestoreQuarantine", new { id = item.Id });

            var success = result.ValueKind == JsonValueKind.Object
                          && result.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
            var message = result.ValueKind == JsonValueKind.Object
                          && result.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString() : null;

            ActionMessage = success
                ? $"« {item.FileName} » a été restauré."
                : $"Restauration impossible : {message ?? "raison inconnue"}.";
        }
        catch (IpcException ex)
        {
            ActionMessage = ex.Code == "admin_required"
                ? "La restauration demande les droits administrateur."
                : $"Le service a refusé la demande ({ex.Code}).";
        }
        catch (TimeoutException) { ActionMessage = "Le service n'a pas répondu à temps."; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            ActionMessage = "Service injoignable.";
        }

        await LoadAsync();
    }
}
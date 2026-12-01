using System.Text.Json;
using System.Windows;
using JArvIs.UI.ViewModels;
using JArvIs.UI.Views;

namespace JArvIs.UI.Services;

/// <summary>
/// Reçoit les notifications ConfirmationRequired, affiche la boîte de confirmation
/// (une seule à la fois) et envoie la décision de l'utilisateur au service.
/// </summary>
public sealed class ConfirmationService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IpcClient _ipc;
    private readonly Queue<ConfirmationRequestDto> _queue = new();
    private bool _showing;

    public ConfirmationService(IpcClient ipc)
    {
        _ipc = ipc;
        _ipc.NotificationReceived += OnNotification;
    }

    private void OnNotification(string type, JsonElement payload)
    {
        if (type != "ConfirmationRequired" || payload.ValueKind != JsonValueKind.Object) return;

        ConfirmationRequestDto? request;
        try
        {
            request = payload.Deserialize<ConfirmationRequestDto>(JsonOptions);
        }
        catch (JsonException)
        {
            return; // payload illisible : on ignore
        }
        if (request is null) return;

        Application.Current.Dispatcher.BeginInvoke(async () =>
        {
            _queue.Enqueue(request);
            await ShowNextAsync();
        });
    }

    private async Task ShowNextAsync()
    {
        if (_showing) return;
        _showing = true;
        try
        {
            while (_queue.Count > 0)
            {
                var request = _queue.Dequeue();
                var window = new ConfirmationWindow(new ConfirmationViewModel(request))
                {
                    Owner = Application.Current.MainWindow
                };

                // true = Autoriser, false = Refuser, null = fenêtre fermée.
                var result = window.ShowDialog();

                // Fermer la fenêtre n'est pas un accord : on n'envoie rien.
                if (result is null) continue;

                try
                {
                    await _ipc.RequestAsync("UserDecision",
                        new { incidentId = request.IncidentId, approved = result == true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"La décision n'a pas pu être envoyée ({ex.Message}).",
                        "jArvIs", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
        finally
        {
            _showing = false;
        }
    }
}
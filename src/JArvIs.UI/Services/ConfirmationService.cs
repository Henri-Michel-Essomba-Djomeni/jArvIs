using System.Text.Json;
using System.Windows;
using JArvIs.UI.ViewModels;
using JArvIs.UI.Views;

namespace JArvIs.UI.Services;

public sealed class ConfirmationService
{
    private readonly IpcClient _ipc;
    private readonly Queue<ConfirmationRequestDto> _queue = new();
    private bool _showing;

    public ConfirmationService(IpcClient ipc)
    {
        _ipc = ipc;
        _ipc.NotificationReceived += (type, payload) =>
        {
            if (type != "ConfirmationRequired") return;
            var request = payload.Deserialize<ConfirmationRequestDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (request is null) return;
            Application.Current.Dispatcher.BeginInvoke(async () =>
            {
                _queue.Enqueue(request);
                await ShowNextAsync();
            });
        };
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
                var result = window.ShowDialog();
                if (result is null) continue; // fermée : pas d'accord, rien n'est envoyé

                try
                {
                    await _ipc.RequestAsync<JsonElement>("UserDecision",
                        new { incidentId = request.IncidentId, approved = result == true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"La décision n'a pas pu être envoyée ({ex.Message}).",
                        "jArvIs", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
        finally { _showing = false; }
    }
}
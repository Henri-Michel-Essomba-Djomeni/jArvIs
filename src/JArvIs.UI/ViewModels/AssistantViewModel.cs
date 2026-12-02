using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Un message de la conversation.</summary>
public sealed record ChatMessage(string Author, string Text, bool IsUser);

/// <summary>Un incident proposé dans la liste. Id vide : le service prend le dernier incident.</summary>
public sealed record IncidentChoice(Guid? Id, string Label);

public sealed partial class AssistantViewModel : PageViewModel
{
    // Le modèle de langage local peut prendre jusqu'à 30 secondes (24.2) : on laisse une marge.
    private static readonly TimeSpan AskTimeout = TimeSpan.FromSeconds(45);
    private static readonly IncidentChoice LastIncident = new(null, "Dernier incident");

    private readonly IpcClient _ipc;

    public ObservableCollection<ChatMessage> Messages { get; } = new();
    public ObservableCollection<IncidentChoice> Incidents { get; } = new();

    public IReadOnlyList<string> Suggestions { get; } = new[]
    {
        "Pourquoi avez-vous réagi ?",
        "Comment restaurer un fichier ?",
        "Est-ce un faux positif ?",
        "Comment fonctionne le score ?"
    };

    [ObservableProperty] private string _question = "";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _sourceText = "Aucune réponse pour l'instant";
    [ObservableProperty] private IncidentChoice? _selectedIncident;

    public AssistantViewModel(IpcClient ipc) : base("Assistant")
    {
        _ipc = ipc;
        IsConnected = ipc.IsConnected;
        Incidents.Add(LastIncident);
        SelectedIncident = LastIncident;

        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(async () =>
            {
                IsConnected = connected;
                if (connected) await LoadIncidentsAsync();
            });
    }

    public async Task LoadIncidentsAsync()
    {
        if (!_ipc.IsConnected) return;
        try
        {
            var list = await _ipc.RequestAsync("GetIncidents", new { limit = 20 });
            var keep = SelectedIncident?.Id;

            var rows = new List<(DateTimeOffset Date, IncidentChoice Choice)>();
            if (list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (!item.TryGetProperty("id", out var idProp) || !Guid.TryParse(idProp.GetString(), out var id)) continue;

                    var date = item.TryGetProperty("updatedAt", out var d) && DateTimeOffset.TryParse(d.GetString(), out var parsed)
                        ? parsed : DateTimeOffset.MinValue;
                    var score = item.TryGetProperty("riskScore", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
                    var path = item.TryGetProperty("subjectPath", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
                    var name = string.IsNullOrEmpty(path) ? "incident" : Path.GetFileName(path);

                    rows.Add((date, new IncidentChoice(id, $"{date.ToLocalTime():dd/MM HH:mm} · score {score} · {name}")));
                }
            }

            Incidents.Clear();
            Incidents.Add(LastIncident);
            foreach (var row in rows.OrderByDescending(r => r.Date)) Incidents.Add(row.Choice);
            SelectedIncident = Incidents.FirstOrDefault(i => i.Id == keep) ?? LastIncident;
        }
        catch (Exception)
        {
            // La liste reste celle d'avant : « Dernier incident » suffit pour poser une question.
        }
    }
    /// <summary>
    /// Ouvre l'assistant sur un incident précis (bouton « Demander à l'assistant » de l'écran Incidents).
    /// On recharge d'abord la liste, car l'incident peut être plus récent que celle affichée.
    /// </summary>
    public async Task ShowIncidentAsync(Guid incidentId)
    {
        await LoadIncidentsAsync();
        SelectedIncident = Incidents.FirstOrDefault(i => i.Id == incidentId) ?? LastIncident;
    }
    [RelayCommand]
    private async Task AskAsync()
    {
        var question = Question.Trim();
        if (question.Length == 0 || IsBusy) return;

        Messages.Add(new ChatMessage("Vous", question, true));
        Question = "";
        IsBusy = true;
        try
        {
            // incidentId vide : il est omis de l'envoi et le service prend le dernier incident.
            var answer = await _ipc.RequestAsync(
                "AskAssistant", new { question, incidentId = SelectedIncident?.Id }, AskTimeout);

            var text = answer.ValueKind == JsonValueKind.Object &&
                       answer.TryGetProperty("answer", out var a) && a.ValueKind == JsonValueKind.String
                ? a.GetString() : null;

            Messages.Add(new ChatMessage("jArvIs",
                string.IsNullOrWhiteSpace(text) ? "Je n'ai pas de réponse à donner." : text, false));
            SourceText = SourceOf(answer);
        }
        catch (Exception ex)
        {
            Messages.Add(new ChatMessage("jArvIs", Describe(ex), false));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SuggestAsync(string? text)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(text)) return;
        Question = text;
        await AskAsync();
    }

    private static string SourceOf(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object) return "";

        if (answer.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(source.GetString()))
            return $"Source : {source.GetString()}";

        var online = answer.TryGetProperty("onlineAvailable", out var o) && o.ValueKind == JsonValueKind.True;
        return online ? "Modèle en ligne disponible" : "Mode hors-ligne";
    }

    private static string Describe(Exception ex) => ex switch
    {
        IpcException { Code: "unknown_type" } => "Le service ne connaît pas l'assistant (module D11 absent de ce service).",
        IpcException e => $"Le service a refusé la demande ({e.Code}).",
        TimeoutException => "L'assistant n'a pas répondu à temps.",
        InvalidOperationException or IOException => "Service injoignable.",
        _ => $"Erreur inattendue ({ex.Message})."
    };
}
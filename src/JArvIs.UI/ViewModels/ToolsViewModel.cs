using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Une ligne de résultat (un finding renvoyé par le service).</summary>
public sealed record FindingRow(string RuleId, string Severity, string Confidence, string Summary)
{
    public static FindingRow From(JsonElement f)
    {
        string Text(string name) =>
            f.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";

        // La gravité peut arriver en nombre (0 à 4) ou en texte selon la sérialisation du service.
        var severity = "";
        if (f.TryGetProperty("severity", out var s))
        {
            severity = s.ValueKind == JsonValueKind.Number
                ? s.GetInt32() switch { 0 => "Info", 1 => "Faible", 2 => "Moyenne", 3 => "Élevée", 4 => "Critique", _ => "?" }
                : s.GetString() ?? "";
        }

        var confidence = f.TryGetProperty("confidence", out var c) && c.ValueKind == JsonValueKind.Number
            ? $"{c.GetDouble():P0}"
            : "";

        return new FindingRow(Text("ruleId"), severity, confidence, Text("summary"));
    }
}

public sealed partial class ToolsViewModel : PageViewModel
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(60);

    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _clipboardTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _lastClipboard;

    public ObservableCollection<FindingRow> Findings { get; } = new();

    [ObservableProperty] private string _filePath = "";
    [ObservableProperty] private string _emailPath = "";
    [ObservableProperty] private string _url = "";
    [ObservableProperty] private string _verdict = "";
    [ObservableProperty] private string _message = "Choisissez un outil.";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private bool _clipboardWatch;   // désactivée par défaut (dossier 26.4)
    [ObservableProperty] private string _clipboardResult = "";

    public ToolsViewModel(IpcClient ipc) : base("Outils")
    {
        _ipc = ipc;
        IsConnected = ipc.IsConnected;
        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(() => IsConnected = connected);
        _clipboardTimer.Tick += OnClipboardTick;
    }

    [RelayCommand]
    private Task ScanFileAsync() =>
        string.IsNullOrWhiteSpace(FilePath)
            ? Say("Indiquez le chemin d'un fichier.")
            : RunAsync("ScanPath", new { path = FilePath.Trim() }, ScanTimeout);

    [RelayCommand]
    private Task CheckUrlAsync() =>
        string.IsNullOrWhiteSpace(Url)
            ? Say("Indiquez une adresse web.")
            : RunAsync("CheckUrl", new { url = Url.Trim(), origin = "user" });

    [RelayCommand]
    private Task AnalyzeEmailAsync() =>
        string.IsNullOrWhiteSpace(EmailPath)
            ? Say("Indiquez le chemin d'un fichier .eml.")
            : RunAsync("AnalyzeEmail", new { path = EmailPath.Trim() });

    private Task Say(string text)
    {
        Message = text;
        return Task.CompletedTask;
    }

    private async Task RunAsync(string type, object payload, TimeSpan? timeout = null)
    {
        if (IsBusy) return;
        IsBusy = true;
        Verdict = "";
        Findings.Clear();
        Message = "Analyse en cours…";
        try
        {
            Show(await _ipc.RequestAsync(type, payload, timeout));
        }
        catch (IpcException ex)
        {
            Message = ex.Code == "admin_required"
                ? "Cette action demande les droits administrateur."
                : $"Le service a refusé la demande ({ex.Code}).";
        }
        catch (TimeoutException) { Message = "Le service n'a pas répondu à temps."; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            Message = "Service injoignable.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Show(JsonElement r)
    {
        if (r.ValueKind != JsonValueKind.Object)
        {
            Message = "Réponse vide du service.";
            return;
        }

        Verdict = r.TryGetProperty("verdict", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        if (r.TryGetProperty("findings", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var f in list.EnumerateArray()) Findings.Add(FindingRow.From(f));

        var error = r.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        Message = !string.IsNullOrEmpty(error) ? error
                : Findings.Count == 0 ? "Aucun signal relevé."
                : $"{Findings.Count} signal(aux) relevé(s).";
    }

    // ---- Surveillance du presse-papiers (dans l'interface : le service ne peut pas le lire) ----

    partial void OnClipboardWatchChanged(bool value)
    {
        _lastClipboard = null;
        if (value) _clipboardTimer.Start();
        else
        {
            _clipboardTimer.Stop();
            ClipboardResult = "";
        }
    }

    private async void OnClipboardTick(object? sender, EventArgs e)
    {
        string? text;
        try { text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : null; }
        catch (Exception) { return; }   // presse-papiers occupé par une autre application

        // Seules les adresses http(s) sont envoyées au service ; tout autre texte est ignoré.
        if (text is null || text == _lastClipboard || text.Length > 2048 || !_ipc.IsConnected ||
            !Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return;

        _lastClipboard = text;   // avant l'appel : pas de répétition si le service est lent
        try
        {
            var r = await _ipc.RequestAsync("CheckUrl", new { url = text, origin = "clipboard" });
            var verdict = r.ValueKind == JsonValueKind.Object && r.TryGetProperty("verdict", out var v) ? v.GetString() : null;
            ClipboardResult = $"{verdict ?? "Analyse impossible"} : {text}";
        }
        catch (Exception)
        {
            ClipboardResult = "Analyse impossible.";
        }
    }
}
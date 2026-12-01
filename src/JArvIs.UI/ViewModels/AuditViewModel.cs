using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Un contrôle du rapport d'audit. Status vaut Pass, Warn, Fail ou Unknown.</summary>
public sealed record AuditRow(
    string Id, string Title, string Status, string Severity, string Detail, string Recommendation)
{
    public string StatusText => Status switch
    {
        "Pass" => "Réussi",
        "Warn" => "Avertissement",
        "Fail" => "Échec",
        _ => "Inconnu"
    };

    public string SeverityText => Severity switch
    {
        "Info" => "Info",
        "Low" => "Gravité faible",
        "Medium" => "Gravité moyenne",
        "High" => "Gravité élevée",
        "Critical" => "Gravité critique",
        _ => Severity
    };

    /// <summary>Une recommandation n'a de sens que pour un échec ou un avertissement.</summary>
    public bool HasRecommendation => Status is "Warn" or "Fail" && !string.IsNullOrWhiteSpace(Recommendation);

    public int Rank => Status switch { "Fail" => 0, "Warn" => 1, "Unknown" => 2, _ => 3 };

    public static AuditRow From(JsonElement item) => new(
        Text(item, "id"), Text(item, "title"),
        Name(item, "status", new[] { "Pass", "Warn", "Fail", "Unknown" }),
        Name(item, "severity", new[] { "Info", "Low", "Medium", "High", "Critical" }),
        Text(item, "detail"), Text(item, "recommendation"));

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>Un nombre (0, 1, 2…) ou un texte, selon la façon dont le service écrit l'énumération.</summary>
    private static string Name(JsonElement e, string name, string[] names)
    {
        if (!e.TryGetProperty(name, out var v)) return "Unknown";
        if (v.ValueKind == JsonValueKind.Number)
            return v.TryGetInt32(out var index) && index >= 0 && index < names.Length ? names[index] : "Unknown";
        var text = v.GetString() ?? "";
        return names.FirstOrDefault(n => n.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? "Unknown";
    }
}

public sealed partial class AuditViewModel : PageViewModel
{
    // Le service s'arrête de lui-même à 60 secondes (22.4) : on lui laisse une marge.
    private static readonly TimeSpan AuditTimeout = TimeSpan.FromSeconds(75);

    private readonly IpcClient _ipc;

    public ObservableCollection<AuditRow> Items { get; } = new();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))]
    private string? _errorMessage;

    [ObservableProperty] private string? _summaryText;
    [ObservableProperty] private string? _generatedText;
    [ObservableProperty] private bool _isConnected;

    public bool IsEmpty => !IsLoading && ErrorMessage is null && Items.Count == 0;

    public AuditViewModel(IpcClient ipc) : base("Audit")
    {
        _ipc = ipc;
        IsConnected = ipc.IsConnected;
        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(() => IsConnected = connected);
    }

    [RelayCommand]
    public async Task RunAuditAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var report = await _ipc.RequestAsync("RunAudit", null, AuditTimeout);
            Show(report);
        }
        catch (IpcException ex)
        {
            ErrorMessage = ex.Code == "unknown_type"
                ? "Le service ne connaît pas l'audit (module D08 absent de ce service)."
                : $"Le service a refusé la demande ({ex.Code}).";
        }
        catch (TimeoutException) { ErrorMessage = "L'audit n'a pas répondu à temps."; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            ErrorMessage = "Service injoignable.";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    private void Show(JsonElement report)
    {
        if (report.ValueKind != JsonValueKind.Object ||
            !report.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            ErrorMessage = "Réponse inattendue du service.";
            return;
        }

        var rows = items.EnumerateArray().Select(AuditRow.From).OrderBy(r => r.Rank).ThenBy(r => r.Id).ToList();

        Items.Clear();
        foreach (var row in rows) Items.Add(row);

        int Count(string status) => rows.Count(r => r.Status == status);
        SummaryText = $"{Count("Fail")} échec(s) · {Count("Warn")} avertissement(s) · " +
                      $"{Count("Unknown")} inconnu(s) · {Count("Pass")} réussi(s)";

        GeneratedText = report.TryGetProperty("generatedAt", out var date) &&
                        date.ValueKind == JsonValueKind.String &&
                        DateTimeOffset.TryParse(date.GetString(), out var parsed)
            ? $"Audit du {parsed.ToLocalTime():dd/MM/yyyy HH:mm}"
            : null;
    }
}
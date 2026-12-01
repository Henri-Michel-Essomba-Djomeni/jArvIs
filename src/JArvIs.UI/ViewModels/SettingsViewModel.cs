using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

/// <summary>Une ligne du journal.</summary>
public sealed record JournalRow(DateTimeOffset Timestamp, string Level, string Category, string Message)
{
    public string TimeText => Timestamp.ToLocalTime().ToString("dd/MM HH:mm:ss");
}

/// <summary>Un module et son interrupteur. Changer Enabled envoie SetModule (sauf pendant un chargement ou une annulation).</summary>
public sealed partial class ModuleSwitch : ObservableObject
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["D01"] = "Analyse de fichiers",
        ["D02"] = "Surveillance (processus, fichiers, registre)",
        ["D03"] = "Réseau et ports",
        ["D04"] = "Protection des e-mails",
        ["D05"] = "Protection web",
        ["D06"] = "Bouclier anti-ransomware",
        ["D07"] = "Périphériques (USB)",
        ["D08"] = "Audit de vulnérabilités",
        ["D09"] = "Threat intelligence",
        ["D10"] = "Réponse autonome",
        ["D11"] = "Assistant IA de sécurité",
        ["D12"] = "Récupération de compte"
    };

    public ModuleSwitch(string code, bool enabled)
    {
        Code = code;
        _enabled = enabled;   // le champ directement : pas d'envoi au service
    }

    public string Code { get; }
    public string Name => Names.TryGetValue(Code, out var name) ? $"{Code} · {name}" : Code;

    /// <summary>Vrai pendant qu'on remet l'interrupteur en place sans rien envoyer.</summary>
    public bool Suppress { get; set; }

    public event Action<ModuleSwitch>? Toggled;

    [ObservableProperty] private bool _enabled;

    partial void OnEnabledChanged(bool value)
    {
        if (!Suppress) Toggled?.Invoke(this);
    }
}

public sealed partial class SettingsViewModel : PageViewModel
{
    public const string ControlledMode = "Autonomie contrôlée (par défaut)";
    public const string AssistanceMode = "Assistance (aucune action automatique)";
    private const int JournalLimit = 100;

    private readonly IpcClient _ipc;
    private readonly Action<Action> _post;
    private readonly string _autonomyFile;

    public ObservableCollection<ModuleSwitch> Modules { get; } = new();
    public ObservableCollection<JournalRow> Journal { get; } = new();

    public IReadOnlyList<string> Modes { get; } = new[] { ControlledMode, AssistanceMode };

    public IReadOnlyList<string> Categories { get; } =
        new[] { "Toutes", "Decision", "Response", "Recovery", "Config", "Service", "Ipc" };

    [ObservableProperty] private bool _isConnected;

    [ObservableProperty] private string _selectedMode = ControlledMode;
    [ObservableProperty] private string _observeBelowText = "40";
    [ObservableProperty] private string _autoActFromText = "70";
    [ObservableProperty] private string? _autonomyMessage;

    [ObservableProperty] private bool _isLoadingModules;
    [ObservableProperty] private string? _modulesMessage;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(JournalIsEmpty))] private bool _isLoadingJournal;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(JournalIsEmpty))] private string? _journalError;
    [ObservableProperty] private string _selectedCategory = "Toutes";

    public bool JournalIsEmpty => !IsLoadingJournal && JournalError is null && Journal.Count == 0;

    public bool AllowAutoActions => SelectedMode == ControlledMode;

    public SettingsViewModel(IpcClient ipc, Action<Action>? post = null, string? autonomyFile = null)
        : base("Paramètres")
    {
        _ipc = ipc;
        _post = post ?? (action => Application.Current.Dispatcher.BeginInvoke(action));
        _autonomyFile = autonomyFile ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "jArvIs", "config", "autonomy.json");
        IsConnected = ipc.IsConnected;

        LoadAutonomyFromFile();

        _ipc.ConnectionChanged += connected => _post(() =>
        {
            IsConnected = connected;
            if (connected) _ = RefreshAllAsync();
        });
    }

    public async Task RefreshAllAsync()
    {
        await LoadModulesAsync();
        await LoadJournalAsync();
    }

    // ---- Autonomie ----

    private void LoadAutonomyFromFile()
    {
        try
        {
            if (!File.Exists(_autonomyFile))
            {
                AutonomyMessage = "Valeurs par défaut affichées (autonomy.json absent).";
                return;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(_autonomyFile));
            var root = doc.RootElement;
            if (root.TryGetProperty("observeBelow", out var below) && below.TryGetInt32(out var b))
                ObserveBelowText = b.ToString();
            if (root.TryGetProperty("autoActFrom", out var from) && from.TryGetInt32(out var f))
                AutoActFromText = f.ToString();
            if (root.TryGetProperty("allowAutoActions", out var allow) &&
                allow.ValueKind is JsonValueKind.True or JsonValueKind.False)
                SelectedMode = allow.GetBoolean() ? ControlledMode : AssistanceMode;
            AutonomyMessage = "Valeurs lues dans autonomy.json.";
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AutonomyMessage = "autonomy.json illisible : valeurs par défaut affichées.";
        }
    }

    [RelayCommand]
    public async Task SaveAutonomyAsync()
    {
        if (!int.TryParse(ObserveBelowText.Trim(), out var observeBelow) ||
            !int.TryParse(AutoActFromText.Trim(), out var autoActFrom))
        {
            AutonomyMessage = "Les deux seuils doivent être des nombres entiers.";
            return;
        }

        if (observeBelow <= 0 || observeBelow >= autoActFrom || autoActFrom > 100)
        {
            AutonomyMessage = "Les seuils doivent respecter 0 < observer en dessous de < agir à partir de ≤ 100.";
            return;
        }

        try
        {
            await _ipc.RequestAsync("SetAutonomy", new { observeBelow, autoActFrom, allowAutoActions = AllowAutoActions });
            AutonomyMessage = AllowAutoActions
                ? "Enregistré : autonomie contrôlée. Le service relit sa configuration automatiquement."
                : "Enregistré : mode Assistance, aucune action automatique. Le service relit sa configuration automatiquement.";
        }
        catch (Exception ex)
        {
            AutonomyMessage = Describe(ex);
        }
    }

    // ---- Modules ----

    [RelayCommand]
    public async Task LoadModulesAsync()
    {
        IsLoadingModules = true;
        ModulesMessage = null;
        try
        {
            var list = await _ipc.RequestAsync("GetModules");
            var rows = new List<ModuleSwitch>();
            if (list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var code = Text(item, "code");
                    if (code.Length == 0) continue;
                    var enabled = item.TryGetProperty("enabled", out var e) && e.ValueKind == JsonValueKind.True;
                    rows.Add(new ModuleSwitch(code, enabled));
                }
            }

            Modules.Clear();
            foreach (var row in rows.OrderBy(r => r.Code))
            {
                row.Toggled += OnModuleToggled;
                Modules.Add(row);
            }
        }
        catch (Exception ex)
        {
            ModulesMessage = Describe(ex);
        }
        finally
        {
            IsLoadingModules = false;
        }
    }

    private void OnModuleToggled(ModuleSwitch row) => _ = ToggleModuleAsync(row);

    public async Task ToggleModuleAsync(ModuleSwitch row)
    {
        var wanted = row.Enabled;
        try
        {
            await _ipc.RequestAsync("SetModule", new { code = row.Code, enabled = wanted });
            ModulesMessage = $"{row.Name} : {(wanted ? "activé" : "désactivé")}.";
        }
        catch (Exception ex)
        {
            // Le service a refusé ou ne répond pas : l'interrupteur revient à son état réel.
            row.Suppress = true;
            row.Enabled = !wanted;
            row.Suppress = false;
            ModulesMessage = Describe(ex);
        }
    }

    // ---- Journal ----

    partial void OnSelectedCategoryChanged(string value) => _ = LoadJournalAsync();

    [RelayCommand]
    public async Task LoadJournalAsync()
    {
        IsLoadingJournal = true;
        JournalError = null;
        try
        {
            var list = await _ipc.RequestAsync("GetJournal", new
            {
                limit = JournalLimit,
                category = SelectedCategory == "Toutes" ? null : SelectedCategory
            });

            Journal.Clear();
            if (list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var date = DateTimeOffset.TryParse(Text(item, "timestamp"), out var parsed)
                        ? parsed : DateTimeOffset.MinValue;
                    Journal.Add(new JournalRow(date, Text(item, "level"), Text(item, "category"), Text(item, "message")));
                }
            }
        }
        catch (Exception ex)
        {
            JournalError = Describe(ex);
        }
        finally
        {
            IsLoadingJournal = false;
            OnPropertyChanged(nameof(JournalIsEmpty));
        }
    }

    // ---- Aides ----

    private static string Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    private static string Describe(Exception ex) => ex switch
    {
        IpcException { Code: "admin_required" } => "Cette action demande les droits administrateur.",
        IpcException e => $"Le service a refusé la demande ({e.Code}).",
        TimeoutException => "Le service n'a pas répondu à temps.",
        InvalidOperationException or IOException => "Service injoignable.",
        _ => $"Erreur inattendue ({ex.Message})."
    };
}
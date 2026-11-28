using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D02;

/// <summary>Règles D02-PROC-* du chapitre 16.7. Les règles registre (RUN-KEY, WINLOGON, IFEO) viendront au Jour 3.</summary>
public sealed class BehaviorDetector : IDetector
{
    // Noms protégés dont l'emplacement légitime est connu (copie locale de 10.5, sans MsMpEng :
    // Defender tourne depuis ProgramData, ce qui donnerait un faux positif).
    private static readonly HashSet<string> WindowsProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "smss", "csrss", "wininit", "winlogon", "services", "lsass",
        "svchost", "dwm", "explorer", "fontdrvhost", "SecurityHealthService",
    };

    private static readonly HashSet<string> OfficeParents = new(StringComparer.OrdinalIgnoreCase)
        { "winword", "excel", "powerpnt", "outlook", "onenote" };

    private static readonly HashSet<string> ShellChildren = new(StringComparer.OrdinalIgnoreCase)
        { "cmd", "powershell", "pwsh", "wscript", "cscript", "mshta", "rundll32", "regsvr32" };

    private static readonly Regex EncodedFlag = new(@"\s[-/]enc", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ILogger<BehaviorDetector> _logger;
    private readonly Func<int, string?> _parentNameResolver;
    private readonly ConcurrentDictionary<int, string> _recentNames = new();
    private readonly string _windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public BehaviorDetector(ILogger<BehaviorDetector> logger, Func<int, string?>? parentNameResolver = null)
    {
        _logger = logger;
        _parentNameResolver = parentNameResolver ?? DefaultResolver;
    }

    public string Name => "D02.BehaviorDetector";
    public string ModuleCode => "D02";

    public bool Handles(SecurityEvent securityEvent) =>
        (securityEvent.Source == "D02.Process" && securityEvent.Kind == "ProcessStarted")
        || (securityEvent.Source == "D02.Registry" && securityEvent.Kind == "RegistryValueSet");

    public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent ev, CancellationToken ct)
    {
        var findings = new List<Finding>();
        try
        {
            if (ev.Source == "D02.Registry")
            {
                AnalyzeRegistry(ev, findings);
                return Task.FromResult<IReadOnlyList<Finding>>(findings);
            }

            string? path = ev.Path;
            string? name = path is null ? null : Path.GetFileNameWithoutExtension(path);
            if (ev.ProcessId is int pid && name is not null) _recentNames[pid] = name;

            if (path is not null && name is not null)
            {
                if (IsMasquerade(name, path))
                    findings.Add(New(ev, "D02-PROC-MASQUERADE", Severity.High, 0.9,
                        $"Un processus nommé {name} tourne depuis un emplacement inhabituel."));

                if (IsRiskyLocation(path))
                    findings.Add(New(ev, "D02-PROC-RISKY-LOCATION", Severity.Low, 0.4,
                        "Le programme a été lancé depuis un dossier temporaire ou de téléchargement."));
            }

            if (name is not null && IsEncodedPowerShell(name, Get(ev, "CommandLine")))
                findings.Add(New(ev, "D02-PROC-ENCODED-POWERSHELL", Severity.Medium, 0.6,
                    "PowerShell a été lancé avec une commande encodée."));

            if (name is not null && ShellChildren.Contains(name) && IsOfficeParent(Get(ev, "ParentProcessId")))
                findings.Add(New(ev, "D02-PROC-OFFICE-SHELL", Severity.High, 0.8,
                    "Une application Office a lancé un interpréteur de commandes."));
        }
        catch (Exception ex)
        {
            // Un détecteur ne fait jamais tomber le service (8.1).
            _logger.LogError(ex, "D02 : erreur dans BehaviorDetector.");
        }
        return Task.FromResult<IReadOnlyList<Finding>>(findings);
    }

    /// <summary>Règles D02-RUN-KEY-ADDED, D02-WINLOGON-MODIFIED et D02-IFEO-DEBUGGER (chapitre 16.7).</summary>
    private void AnalyzeRegistry(SecurityEvent ev, List<Finding> findings)
    {
        string key = Get(ev, "Key") ?? "";
        string valueName = Get(ev, "ValueName") ?? "";
        string newValue = (Get(ev, "NewValue") ?? "").Trim();
        bool added = Get(ev, "OldValue") is null;

        if (key.Contains(@"\Image File Execution Options\", StringComparison.OrdinalIgnoreCase))
        {
            if (added && valueName.Equals("Debugger", StringComparison.OrdinalIgnoreCase))
                findings.Add(New(ev, "D02-IFEO-DEBUGGER", Severity.High, 0.8,
                    "Un débogueur a été associé à un programme (technique de détournement)."));
        }
        else if (key.EndsWith(@"\Winlogon", StringComparison.OrdinalIgnoreCase))
        {
            string expectedUserinit = Path.Combine(_windir, "system32", "userinit.exe") + ",";
            bool bad =
                (valueName.Equals("Shell", StringComparison.OrdinalIgnoreCase)
                    && !newValue.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
                || (valueName.Equals("Userinit", StringComparison.OrdinalIgnoreCase)
                    && !newValue.Equals(expectedUserinit, StringComparison.OrdinalIgnoreCase));
            if (bad)
                findings.Add(New(ev, "D02-WINLOGON-MODIFIED", Severity.High, 0.9,
                    $"La valeur Winlogon {valueName} a été modifiée."));
        }
        else if (key.EndsWith(@"\CurrentVersion\Run", StringComparison.OrdinalIgnoreCase)
              || key.EndsWith(@"\CurrentVersion\RunOnce", StringComparison.OrdinalIgnoreCase))
        {
            if (!added) return;   // la règle vise les nouvelles valeurs
            bool risky = ev.Path is not null && IsRiskyLocation(ev.Path);
            findings.Add(New(ev, "D02-RUN-KEY-ADDED", risky ? Severity.High : Severity.Medium, risky ? 0.8 : 0.6,
                risky
                    ? "Un programme situé dans un dossier à risque a été ajouté au démarrage."
                    : "Un programme a été ajouté au démarrage de Windows."));
        }
    }

    private bool IsMasquerade(string name, string path)
    {
        if (!WindowsProcessNames.Contains(name)) return false;
        string? dir = Path.GetDirectoryName(path)?.TrimEnd('\\');
        if (dir is null) return false;
        string[] valid =
        {
            Path.Combine(_windir, "System32"),
            Path.Combine(_windir, "SysWOW64"),
            _windir.TrimEnd('\\'),   // explorer.exe vit directement dans le dossier Windows
        };
        // Le dossier Windows lui-même n'est valide que pour explorer.exe.
        foreach (var v in valid)
        {
            if (!string.Equals(dir, v, StringComparison.OrdinalIgnoreCase)) continue;
            bool isWindowsRoot = string.Equals(v, _windir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            if (!isWindowsRoot || name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private static bool IsRiskyLocation(string path)
    {
        string p = path.Replace('/', '\\');
        if (p.Contains(@"\AppData\Local\Programs\", StringComparison.OrdinalIgnoreCase)) return false;
        return p.Contains(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\AppData\Roaming\", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsEncodedPowerShell(string name, string? commandLine) =>
        (name.Equals("powershell", StringComparison.OrdinalIgnoreCase) || name.Equals("pwsh", StringComparison.OrdinalIgnoreCase))
        && commandLine is not null && EncodedFlag.IsMatch(commandLine);

    private bool IsOfficeParent(string? parentPidText)
    {
        if (!int.TryParse(parentPidText, out int ppid)) return false;
        string? parent = _recentNames.TryGetValue(ppid, out var cached) ? cached : _parentNameResolver(ppid);
        return parent is not null && OfficeParents.Contains(parent);
    }

    private static string? DefaultResolver(int pid)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName; }
        catch { return null; }   // parent déjà terminé
    }

    private static string? Get(SecurityEvent ev, string key) => ev.Data.TryGetValue(key, out var v) ? v : null;

    private static Finding New(SecurityEvent ev, string ruleId, Severity severity, double confidence, string summary) =>
        new(Guid.NewGuid(), ev.Id, ruleId, severity, confidence, summary);
}

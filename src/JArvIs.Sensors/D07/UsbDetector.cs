using System.Diagnostics;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D07;

/// <summary>Analyse d'un support à son insertion (chapitre 21.4). Travaille sur Data["Root"], pas sur la lettre.</summary>
public sealed class UsbDetector : IDetector
{
    private const int MaxDepth = 3;
    private const int MaxEntries = 2000;
    private const int MaxScanRequests = 100;
    private static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(30);

    private static readonly HashSet<string> Executable = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".scr", ".com", ".bat", ".cmd", ".vbs", ".js", ".ps1" };

    private static readonly HashSet<string> DocumentLike = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".pdf", ".doc", ".docx", ".xls", ".xlsx",
        ".ppt", ".pptx", ".txt", ".rtf", ".mp3", ".mp4", ".avi",
    };

    // Extensions analysables par D01 (chapitre 15.2).
    private static readonly HashSet<string> Analyzable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".scr", ".com", ".msi", ".sys", ".js", ".jse", ".vbs", ".vbe", ".wsf",
        ".ps1", ".bat", ".cmd", ".hta", ".jar", ".lnk", ".iso",
    };

    private readonly ILogger<UsbDetector> _logger;
    private readonly IEventPublisher _publisher;
    private readonly ITrustedDevices _trusted;

    public UsbDetector(ILogger<UsbDetector> logger, IEventPublisher publisher, ITrustedDevices trusted)
    {
        _logger = logger;
        _publisher = publisher;
        _trusted = trusted;
    }

    public string Name => "D07.UsbDetector";
    public string ModuleCode => "D07";

    public bool Handles(SecurityEvent securityEvent) =>
        securityEvent.Source == "D07.Device" && securityEvent.Kind == "DeviceArrived";

    public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent ev, CancellationToken ct)
    {
        var findings = new List<Finding>();
        try
        {
            if (!Handles(ev)) return findings;

            string? root = Get(ev, "Root");
            if (root is not null && Directory.Exists(root))
            {
                var scan = Scan(root, ct);

                if (scan.Autorun)
                    findings.Add(New(ev, "D07-AUTORUN", Severity.Medium, 0.6,
                        "Le support contient un fichier autorun.inf à la racine."));
                if (scan.RootExecutable)
                    findings.Add(New(ev, "D07-ROOT-EXECUTABLE", Severity.Low, 0.4,
                        "Le support contient un programme directement à la racine."));
                if (scan.DoubleExtension is not null)
                    findings.Add(New(ev, "D07-DOUBLE-EXT", Severity.High, 0.8,
                        $"Le fichier {scan.DoubleExtension} cache un programme derrière une extension de document."));
                if (scan.RootShortcut && scan.RootHiddenFolder)
                    findings.Add(New(ev, "D07-LNK-HIDDEN-FOLDER", Severity.Medium, 0.6,
                        "Le support contient un raccourci et un dossier caché à la racine (motif classique des vers sur clé USB)."));

                foreach (string path in scan.ToScan)
                {
                    var data = new Dictionary<string, string> { ["Path"] = path };
                    var request = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D01.Scan",
                        "ScanRequested", null, path, null, data);
                    await _publisher.PublishAsync(request, ct);
                }
            }

            // Numéro de série absent de l'événement : support inconnu quand même (scénario S4).
            if (!_trusted.Contains(Get(ev, "SerialNumber")))
                findings.Add(New(ev, "D07-UNKNOWN-DEVICE", Severity.Low, 0.2,
                    "Ce support n'est pas dans la liste des appareils de confiance."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Un détecteur ne fait jamais tomber le service (8.1).
            _logger.LogError(ex, "D07 : erreur dans UsbDetector.");
        }
        return findings;
    }

    private sealed record ScanResult(
        bool Autorun, bool RootExecutable, bool RootShortcut, bool RootHiddenFolder,
        string? DoubleExtension, List<string> ToScan);

    /// <summary>Parcours en largeur : profondeur 3, 2 000 entrées et 30 secondes au maximum.</summary>
    private static ScanResult Scan(string root, CancellationToken ct)
    {
        bool autorun = false, rootExe = false, rootLnk = false, rootHidden = false;
        string? doubleExt = null;
        var toScan = new List<string>();

        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((root, 0));
        int entries = 0;
        var clock = Stopwatch.StartNew();
        bool stop = false;

        while (queue.Count > 0 && !stop)
        {
            ct.ThrowIfCancellationRequested();
            var (dir, depth) = queue.Dequeue();
            try
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    if (entries >= MaxEntries || clock.Elapsed >= MaxDuration) { stop = true; break; }
                    entries++;

                    FileAttributes attr;
                    try { attr = File.GetAttributes(entry); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

                    string name = Path.GetFileName(entry);
                    if ((attr & FileAttributes.Directory) != 0)
                    {
                        if (depth == 0 && (attr & FileAttributes.Hidden) != 0) rootHidden = true;
                        // On ne suit pas les points de jonction (boucles possibles).
                        if (depth + 1 < MaxDepth && (attr & FileAttributes.ReparsePoint) == 0)
                            queue.Enqueue((entry, depth + 1));
                        continue;
                    }

                    string ext = Path.GetExtension(name);
                    if (depth == 0)
                    {
                        if (name.Equals("autorun.inf", StringComparison.OrdinalIgnoreCase)) autorun = true;
                        if (Executable.Contains(ext)) rootExe = true;
                        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) rootLnk = true;
                    }

                    if (doubleExt is null && Executable.Contains(ext))
                    {
                        string inner = Path.GetExtension(Path.GetFileNameWithoutExtension(name));
                        if (DocumentLike.Contains(inner)) doubleExt = name;
                    }

                    if (toScan.Count < MaxScanRequests && Analyzable.Contains(ext)) toScan.Add(entry);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // dossier illisible : on continue avec les autres
            }
        }
        return new ScanResult(autorun, rootExe, rootLnk, rootHidden, doubleExt, toScan);
    }

    private static string? Get(SecurityEvent ev, string key) => ev.Data.TryGetValue(key, out var v) ? v : null;

    private static Finding New(SecurityEvent ev, string ruleId, Severity severity, double confidence, string summary) =>
        new(Guid.NewGuid(), ev.Id, ruleId, severity, confidence, summary);
}

// EventInjector (T25) : injecte des evenements dans le service jArvIs (build Debug) via le tube nomme.
// Necessite le DebugIpcHandler (T10) cote service, et un terminal ADMINISTRATEUR.
// Usage :
//   EventInjector connection --pid 4242 [--remote 203.0.113.50] [--port 4444] [--image C:\x.exe]
//   EventInjector device --root C:\jarvis-lab\fake-usb [--serial ABC123] [--label USB] [--fs FAT32]
// Options communes : --repeat N (defaut 1), --delay MS entre deux envois (defaut 0), --pipe NOM (defaut jarvis-ipc)
// Marquage pour le jeu de donnees : --scenario S2 (Data["Scenario"]) et --run N (Data["ReplayId"], defaut = identifiant de cette execution)
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Usage();
    return args.Length == 0 ? 2 : 0;
}

var command = args[0].ToLowerInvariant();
var opts = ParseOptions(args.Skip(1).ToArray());
if (command is not ("connection" or "device"))
{
    Console.Error.WriteLine($"Commande inconnue : {command}");
    Usage();
    return 2;
}

var pipeName = Get(opts, "pipe", "jarvis-ipc");
if (!int.TryParse(Get(opts, "repeat", "1"), out var repeat) || repeat < 1) repeat = 1;
if (!int.TryParse(Get(opts, "delay", "0"), out var delayMs) || delayMs < 0) delayMs = 0;

var failures = 0;
for (var i = 0; i < repeat; i++)
{
    SecurityEvent? ev;
    try
    {
        ev = command == "connection" ? BuildConnection(opts, i) : BuildDevice(opts, i);
        ev = Tag(ev, opts);
    }
    catch (ArgumentException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }

    var ok = await SendAsync(pipeName, ev, i + 1, repeat);
    if (!ok) failures++;
    if (delayMs > 0 && i < repeat - 1) await Task.Delay(delayMs);
}

return failures == 0 ? 0 : 1;

static SecurityEvent Tag(SecurityEvent ev, Dictionary<string, string> o)
{
    // Marque l'evenement avec son scenario et son numero de rejeu (lus par le jeu de donnees).
    // Ces cles servent a regrouper les incidents ; elles ne doivent pas devenir des caracteristiques du modele.
    var data = new Dictionary<string, string>(ev.Data);
    var hasScenario = o.TryGetValue("scenario", out var scenario) && scenario.Length > 0 && scenario != "true";
    if (hasScenario) data["Scenario"] = scenario!.ToUpperInvariant();

    if (o.TryGetValue("run", out var run) && run.Length > 0 && run != "true")
        data["ReplayId"] = run;
    else if (hasScenario)
        data["ReplayId"] = Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("yyyyMMddHHmmss");

    return ev with { Data = data };
}

static void Usage()
{
    Console.WriteLine("EventInjector (VM de test, service en Debug, terminal administrateur)");
    Console.WriteLine("  connection --pid N [--remote IP] [--port P] [--image CHEMIN]");
    Console.WriteLine("  device --root DOSSIER [--serial S] [--label L] [--fs FS]");
    Console.WriteLine("  Communes : --repeat N  --delay MS  --pipe NOM");
    Console.WriteLine("  Marquage : --scenario S2  --run N   (ajoute Data[Scenario] et Data[ReplayId])");
}

static Dictionary<string, string> ParseOptions(string[] a)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < a.Length; i++)
    {
        if (!a[i].StartsWith("--", StringComparison.Ordinal)) continue;
        var key = a[i].Substring(2);
        var value = (i + 1 < a.Length && !a[i + 1].StartsWith("--", StringComparison.Ordinal)) ? a[++i] : "true";
        d[key] = value;
    }
    return d;
}

static string Get(Dictionary<string, string> d, string key, string fallback)
    => d.TryGetValue(key, out var v) ? v : fallback;

static SecurityEvent BuildConnection(Dictionary<string, string> o, int index)
{
    if (!o.TryGetValue("pid", out var pidText) || !int.TryParse(pidText, out var pid))
        throw new ArgumentException("--pid N est obligatoire pour 'connection'.");

    var image = Get(o, "image", "");
    if (image.Length == 0)
    {
        try { image = Process.GetProcessById(pid).MainModule?.FileName ?? ""; }
        catch (Exception) { image = ""; }
    }

    var data = new Dictionary<string, string>
    {
        ["LocalAddress"] = "10.0.0.5",
        ["LocalPort"] = (49152 + index).ToString(),
        ["RemoteAddress"] = Get(o, "remote", "203.0.113.50"),
        ["RemotePort"] = Get(o, "port", "4444"),
    };
    if (image.Length > 0) data["ImagePath"] = image;

    return new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D03.Network", "ConnectionOpened", pid, null, null, data);
}

static SecurityEvent BuildDevice(Dictionary<string, string> o, int index)
{
    if (!o.TryGetValue("root", out var root) || root.Length == 0)
        throw new ArgumentException("--root DOSSIER est obligatoire pour 'device'.");

    var data = new Dictionary<string, string>
    {
        ["Root"] = root,
        ["DriveLetter"] = root.Length >= 2 && root[1] == ':' ? root.Substring(0, 2) : "X:",
        ["VolumeLabel"] = Get(o, "label", "USB"),
        ["FileSystem"] = Get(o, "fs", "FAT32"),
    };
    if (o.TryGetValue("serial", out var serial) && serial.Length > 0) data["SerialNumber"] = serial;

    return new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D07.Device", "DeviceArrived", null, null, null, data);
}

static async Task<bool> SendAsync(string pipeName, SecurityEvent ev, int n, int total)
{
    try
    {
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);

        var utf8 = new UTF8Encoding(false);
        using var reader = new StreamReader(client, utf8, false, 4096, leaveOpen: true);
        await using var writer = new StreamWriter(client, utf8, 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };

        var payload = JsonSerializer.SerializeToElement(ev, IpcJson.Options);
        var request = new IpcRequest("InjectEvent", Guid.NewGuid().ToString("N"), payload);
        await writer.WriteLineAsync(JsonSerializer.Serialize(request, IpcJson.Options));

        var line = await reader.ReadLineAsync();
        if (line is null)
        {
            Console.Error.WriteLine($"[{n}/{total}] Le service a ferme la connexion sans repondre.");
            return false;
        }

        var response = JsonSerializer.Deserialize<IpcResponse>(line, IpcJson.Options);
        if (response?.Error is { Length: > 0 } error)
        {
            Console.Error.WriteLine($"[{n}/{total}] Refuse par le service : {error}");
            Console.Error.WriteLine("  (Le DebugIpcHandler, T10, est-il present dans ce build Debug ? Terminal administrateur ?)");
            return false;
        }

        Console.WriteLine($"[{n}/{total}] {ev.Kind} ({ev.Source}) envoye, id {ev.Id}");
        return true;
    }
    catch (TimeoutException)
    {
        Console.Error.WriteLine($"Tube '{pipeName}' introuvable : le service jArvIs est-il demarre ?");
        return false;
    }
    catch (IOException ex)
    {
        Console.Error.WriteLine($"Erreur d'echange avec le service : {ex.Message}");
        return false;
    }
}
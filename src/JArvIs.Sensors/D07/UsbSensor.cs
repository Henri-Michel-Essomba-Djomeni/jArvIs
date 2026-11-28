using System.Management;
using System.Text.RegularExpressions;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D07;

/// <summary>Écoute WMI l'arrivée d'un volume (chapitre 21.3) et publie DeviceArrived pour les supports amovibles.</summary>
public sealed class UsbSensor : ISensor
{
    private static readonly Regex DriveName = new(@"^[A-Za-z]:$", RegexOptions.Compiled);

    private readonly ILogger<UsbSensor> _logger;
    private ManagementEventWatcher? _watcher;
    private IEventPublisher? _publisher;

    public UsbSensor(ILogger<UsbSensor> logger) => _logger = logger;

    public string Name => "D07.UsbSensor";
    public string ModuleCode => "D07";

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _publisher = publisher;
        try
        {
            _watcher = new ManagementEventWatcher(
                new WqlEventQuery("SELECT * FROM Win32_VolumeChangeEvent WHERE EventType = 2"));
            _watcher.EventArrived += OnArrived;
            _watcher.Start();
            _logger.LogInformation("D07 : écoute des supports amovibles active.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D07 : écoute WMI des supports amovibles impossible, capteur inactif.");
            DisposeWatcher();
        }
        return Task.CompletedTask;
    }

    private void OnArrived(object sender, EventArrivedEventArgs e)
    {
        try
        {
            string? drive = (e.NewEvent["DriveName"] as string)?.Trim().TrimEnd('\\');
            if (drive is null || !DriveName.IsMatch(drive)) return;

            var info = new DriveInfo(drive);
            // Limite assumée (21.3) : un disque externe vu comme Fixed n'est pas analysé.
            if (info.DriveType != DriveType.Removable) return;

            var data = new Dictionary<string, string>
            {
                ["Root"] = drive + "\\",
                ["DriveLetter"] = drive,
            };
            TryAdd(data, "VolumeLabel", () => info.VolumeLabel);
            TryAdd(data, "FileSystem", () => info.DriveFormat);
            string? serial = ReadSerial(drive);
            if (serial is not null) data["SerialNumber"] = serial;

            var ev = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D07.Device", "DeviceArrived",
                null, null, null, data);
            _ = _publisher!.PublishAsync(ev).AsTask();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D07 : erreur à la publication d'un DeviceArrived.");
        }
    }

    private static void TryAdd(Dictionary<string, string> data, string key, Func<string> read)
    {
        try
        {
            string value = read();
            if (!string.IsNullOrEmpty(value)) data[key] = value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string? ReadSerial(string drive)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                $"SELECT VolumeSerialNumber FROM Win32_LogicalDisk WHERE DeviceID = '{drive}'");
            foreach (ManagementBaseObject item in searcher.Get())
            {
                using (item)
                {
                    return item["VolumeSerialNumber"] as string;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        return null;
    }

    public Task StopAsync(CancellationToken ct)
    {
        DisposeWatcher();
        return Task.CompletedTask;
    }

    private void DisposeWatcher()
    {
        if (_watcher is null) return;
        try { _watcher.EventArrived -= OnArrived; _watcher.Stop(); } catch { }
        _watcher.Dispose();
        _watcher = null;
    }
}

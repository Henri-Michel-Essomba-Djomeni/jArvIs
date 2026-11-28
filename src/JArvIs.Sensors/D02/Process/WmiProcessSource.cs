using System.Management;

namespace JArvIs.Sensors.D02.Process;

/// <summary>Repli (R2) : Win32_ProcessStartTrace via WMI.</summary>
public sealed class WmiProcessSource : IProcessSource
{
    private ManagementEventWatcher? _watcher;

    public event Action<ProcessInfo>? ProcessStarted;

    public void Start()
    {
        _watcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace"));
        _watcher.EventArrived += (_, e) =>
        {
            try
            {
                int pid = Convert.ToInt32(e.NewEvent["ProcessID"]);
                int ppid = Convert.ToInt32(e.NewEvent["ParentProcessID"]);
                string name = (string)e.NewEvent["ProcessName"];
                var info = ProcessInfoFactory.Build(pid, ppid, name, commandLine: null);
                if (info is not null) ProcessStarted?.Invoke(info);
            }
            catch { /* un capteur ne fait jamais tomber le service */ }
        };
        _watcher.Start();
    }

    public void Stop()
    {
        try { _watcher?.Stop(); } catch { }
        _watcher?.Dispose();
    }
}

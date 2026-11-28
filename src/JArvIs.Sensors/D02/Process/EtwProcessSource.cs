using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace JArvIs.Sensors.D02.Process;

/// <summary>Source principale : session ETW noyau (droits administrateur requis).</summary>
public sealed class EtwProcessSource : IProcessSource
{
    private TraceEventSession? _session;
    private Task? _loop;

    public event Action<ProcessInfo>? ProcessStarted;

    public void Start()
    {
        // Peut lever : droits insuffisants, ou une autre session noyau est dÃ©jÃ  ouverte.
        // C'est voulu : ProcessSensor attrape l'exception et bascule sur WMI (risque R2).
        _session = new TraceEventSession("JArvIsKernelSession");
        _session.EnableKernelProvider(KernelTraceEventParser.Keywords.Process);

        _session.Source.Kernel.ProcessStart += data =>
        {
            // Les noms exacts des propriÃ©tÃ©s se confirment Ã  la compilation (dossier 16.4).
            var info = ProcessInfoFactory.Build(
                data.ProcessID, data.ParentID, data.ImageFileName, data.CommandLine);
            if (info is not null) ProcessStarted?.Invoke(info);
        };

        // Process() bloque jusqu'Ã  l'arrÃªt : on l'exÃ©cute hors du thread appelant.
        _loop = Task.Run(() => _session.Source.Process());
    }

    public void Stop()
    {
        _session?.Dispose();   // dÃ©bloque Process()
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { /* arrÃªt en cours */ }
    }
}

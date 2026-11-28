using Diag = System.Diagnostics;

namespace JArvIs.Sensors.D02.Process;

/// <summary>ComplÃ¨te ce que la source fournit : chemin complet et date de dÃ©marrage (16.4).</summary>
internal static class ProcessInfoFactory
{
    public static ProcessInfo? Build(int pid, int ppid, string? imageName, string? commandLine)
    {
        try
        {
            using var p = Diag.Process.GetProcessById(pid);
            // La date de dÃ©marrage est indispensable : D10 la vÃ©rifie avant de suspendre (11.5).
            var start = p.StartTime.ToUniversalTime();

            string? path = null;
            try { path = p.MainModule?.FileName; }   // accÃ¨s refusÃ© possible : on laisse null
            catch { }

            return new ProcessInfo(pid, ppid, path ?? imageName, commandLine, new DateTimeOffset(start, TimeSpan.Zero));
        }
        catch
        {
            return null;   // processus dÃ©jÃ  terminÃ© : ignorÃ©
        }
    }
}

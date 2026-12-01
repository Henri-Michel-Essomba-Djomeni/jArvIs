using System.ComponentModel;
using System.Diagnostics;

namespace JArvIs.Service.Orchestration;

/// <summary>Lit la date de démarrage avec <see cref="Process"/> ; un PID réutilisé sera donc détecté par le Response.</summary>
public sealed class SystemProcessStartTimeProvider : IProcessStartTimeProvider
{
    public DateTimeOffset? GetStartTimeUtc(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException
                                       or Win32Exception or NotSupportedException)
        {
            return null;   // processus terminé, protégé ou inaccessible
        }
    }
}

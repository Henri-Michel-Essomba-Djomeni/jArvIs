using System.ComponentModel;
using System.Diagnostics;

namespace JArvIs.Decision.Safety;

public sealed class SystemProcessResolver : IProcessResolver
{
    public ProcessIdentity? Resolve(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            string? imagePath = null;
            try
            {
                imagePath = process.MainModule?.FileName;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Emplacement illisible : ProtectedTargets décidera par prudence.
            }
            return new ProcessIdentity(process.ProcessName, imagePath);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null;   // processus déjà terminé
        }
    }
}
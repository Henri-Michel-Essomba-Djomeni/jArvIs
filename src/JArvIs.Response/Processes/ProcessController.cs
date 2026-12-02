using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace JArvIs.Response.Processes;

/// <summary>Suspension, reprise et arrêt de processus (11.5). Chaque opération vérifie d'abord la date de démarrage.</summary>
public sealed class ProcessController
{
    private static readonly TimeSpan StartTolerance = TimeSpan.FromSeconds(2);

    private const string ReusedMessage = "le PID appartient maintenant à un autre programme (date de démarrage différente)";

    private enum Lookup { Found, NotFound, Reused, Unreadable }

    public ProcessResult Suspend(int processId, DateTimeOffset expectedStartUtc)
    {
        if (!TryOpen(processId, expectedStartUtc, out var process, out var lookup))
            return Describe(lookup);

        using (process)
            return Signal(processId, NativeMethods.NtSuspendProcess, "suspension", $"processus {processId} suspendu");
    }

    /// <summary>Un processus déjà terminé (ou remplacé par un autre sur le même PID) n'a plus rien à reprendre : c'est un succès.</summary>
    public ProcessResult Resume(int processId, DateTimeOffset expectedStartUtc)
    {
        if (!TryOpen(processId, expectedStartUtc, out var process, out var lookup))
        {
            return lookup is Lookup.NotFound or Lookup.Reused
                ? ProcessResult.Ok("le processus d'origine n'existe plus : rien à reprendre")
                : Describe(lookup);
        }

        using (process)
            return Signal(processId, NativeMethods.NtResumeProcess, "reprise", $"processus {processId} repris");
    }

    /// <summary>Arrête le processus et ses enfants. Non réversible : la confirmation est exigée en amont (PreconditionChecker).</summary>
    public ProcessResult Terminate(int processId, DateTimeOffset expectedStartUtc)
    {
        if (!TryOpen(processId, expectedStartUtc, out var process, out var lookup))
            return Describe(lookup);

        using (process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or AggregateException)
            {
                // Un enfant a pu résister ou le processus s'est arrêté seul : on juge sur l'état final.
                if (!HasExited(process))
                    return ProcessResult.Failed($"impossible d'arrêter le processus : {ex.Message}");
            }

            return process.WaitForExit(5000)
                ? ProcessResult.Ok($"processus {processId} arrêté")
                : ProcessResult.Failed($"le processus {processId} ne s'est pas arrêté dans les 5 secondes");
        }
    }

    private static bool TryOpen(int processId, DateTimeOffset expectedStartUtc,
        [NotNullWhen(true)] out Process? process, out Lookup lookup)
    {
        process = null;

        Process candidate;
        try
        {
            candidate = Process.GetProcessById(processId);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            lookup = Lookup.NotFound;
            return false;
        }

        try
        {
            var start = new DateTimeOffset(candidate.StartTime.ToUniversalTime());
            if ((start - expectedStartUtc).Duration() > StartTolerance)
            {
                candidate.Dispose();
                lookup = Lookup.Reused;
                return false;
            }
        }
        catch (InvalidOperationException)
        {
            candidate.Dispose();
            lookup = Lookup.NotFound;   // terminé entre-temps
            return false;
        }
        catch (Win32Exception)
        {
            candidate.Dispose();
            lookup = Lookup.Unreadable;
            return false;
        }

        process = candidate;
        lookup = Lookup.Found;
        return true;
    }

    private static ProcessResult Describe(Lookup lookup) => lookup switch
    {
        Lookup.NotFound => ProcessResult.Failed("processus introuvable (déjà terminé)"),
        Lookup.Reused => ProcessResult.Failed(ReusedMessage),
        _ => ProcessResult.Failed("impossible de lire la date de démarrage du processus (accès refusé)")
    };

    private static ProcessResult Signal(int processId, Func<IntPtr, int> action, string operation, string success)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSuspendResume, false, processId);
        if (handle == IntPtr.Zero)
            return ProcessResult.Failed($"impossible d'ouvrir le processus (erreur Windows {Marshal.GetLastWin32Error()})");

        try
        {
            var status = action(handle);
            return status == 0
                ? ProcessResult.Ok(success)
                : ProcessResult.Failed($"échec de la {operation} : statut NT 0x{status:X8}");
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
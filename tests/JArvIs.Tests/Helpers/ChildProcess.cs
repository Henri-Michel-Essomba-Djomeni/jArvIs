using System.Diagnostics;

namespace JArvIs.Tests.Helpers;

/// <summary>Petit programme « compteur » : ping -t écrit une ligne par seconde ; suspendu, il n'en écrit plus.</summary>
internal sealed class ChildProcess : IDisposable
{
    private readonly Process _process;
    private int _lines;

    public ChildProcess()
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-t 127.0.0.1")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        _process = new Process { StartInfo = info };
        _process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) Interlocked.Increment(ref _lines);
        };
        _process.Start();
        _process.BeginOutputReadLine();
    }

    public int Id => _process.Id;

    public DateTimeOffset StartUtc => new(_process.StartTime.ToUniversalTime());

    public string Target => JArvIs.Response.Safety.ProcessTarget.Format(Id, StartUtc);

    public int Lines => Volatile.Read(ref _lines);

    public bool HasExited => _process.HasExited;

    public async Task<bool> WaitForLinesAsync(int atLeast, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (Lines < atLeast)
        {
            if (DateTime.UtcNow > deadline) return false;
            await Task.Delay(50, CancellationToken.None);
        }
        return true;
    }

    public void WaitForExit() => _process.WaitForExit(5000);

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(5000);   // le processus doit avoir réellement disparu avant de continuer
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Déjà arrêté.
        }
        _process.Dispose();
    }
}
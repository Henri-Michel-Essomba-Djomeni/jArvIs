using System.Runtime.InteropServices;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D06;

/// <summary>Désigne le processus qui écrit le plus d'octets (chapitre 20.4).</summary>
public interface IIoSampler
{
    /// <summary>Pid du processus dont WriteTransferCount a le plus augmenté sur la fenêtre,
    /// ou null si l'augmentation est inférieure à minBytes (pas d'attribution).</summary>
    int? TopWriter(TimeSpan window, ulong minBytes);
}

/// <summary>Mesure toutes les 2 s le total d'octets écrits par chaque processus accessible.</summary>
public sealed class IoSampler : ISensor, IIoSampler
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan KeepFor = TimeSpan.FromSeconds(30);

    private sealed record Reading(DateTimeOffset At, Dictionary<int, ulong> Writes);

    private readonly ILogger<IoSampler> _logger;
    private readonly TimeProvider _time;
    private readonly Func<IReadOnlyDictionary<int, ulong>> _reader;
    private readonly int _selfPid;
    private readonly List<Reading> _snapshots = new();
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public IoSampler(ILogger<IoSampler> logger, TimeProvider? timeProvider = null,
        Func<IReadOnlyDictionary<int, ulong>>? reader = null, int? selfPid = null)
    {
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _reader = reader ?? (() => ReadAllWriteCounters());
        _selfPid = selfPid ?? Environment.ProcessId;
    }

    public string Name => "D06.IoSampler";
    public string ModuleCode => "D06";

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loop = Task.Run(() => LoopAsync(_cts.Token));
        return Task.CompletedTask;
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try { Snapshot(); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "D06 : lecture des compteurs d'écriture impossible.");
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { /* arrêt du service */ }
    }

    /// <summary>Relève les compteurs maintenant et garde le résultat.</summary>
    public void Snapshot()
    {
        var now = _time.GetUtcNow();
        var writes = new Dictionary<int, ulong>(_reader());
        lock (_lock)
        {
            _snapshots.Add(new Reading(now, writes));
            _snapshots.RemoveAll(s => now - s.At > KeepFor);
        }
    }

    public int? TopWriter(TimeSpan window, ulong minBytes)
    {
        var now = _time.GetUtcNow();
        var latest = _reader();   // relevé frais : l'alerte ne doit pas rater les dernières secondes

        Reading? baseline;
        lock (_lock)
        {
            baseline = _snapshots.Where(s => now - s.At <= window).OrderBy(s => s.At).FirstOrDefault();
        }
        if (baseline is null) return null;

        int? best = null;
        ulong bestDelta = 0;
        foreach (var (pid, written) in latest)
        {
            if (pid == _selfPid) continue;   // jArvIs ne s'accuse pas lui-même
            baseline.Writes.TryGetValue(pid, out ulong before);   // processus nouveau : on part de 0
            if (written < before) continue;                      // pid réutilisé : mesure inutilisable
            ulong delta = written - before;
            if (delta > bestDelta) { best = pid; bestDelta = delta; }
        }
        return bestDelta >= minBytes && bestDelta > 0 ? best : null;
    }

    public Task StopAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        return Task.CompletedTask;
    }

    // ---------- Windows ----------

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint ProcessQueryLimitedInformation = 0x1000;

    /// <summary>Octets écrits par chaque processus accessible (accès refusé : ignoré).</summary>
    public static Dictionary<int, ulong> ReadAllWriteCounters()
    {
        var result = new Dictionary<int, ulong>();
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            using (p)
            {
                int pid = p.Id;
                if (pid <= 4) continue;   // Idle et System
                IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
                if (handle == IntPtr.Zero) continue;
                try
                {
                    if (GetProcessIoCounters(handle, out var c)) result[pid] = c.WriteTransferCount;
                }
                finally { CloseHandle(handle); }
            }
        }
        return result;
    }
}

using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class AdviceWorkerTests : IDisposable
{
    private readonly TempRoot _root = new();

    private sealed class SignalingAdviceLog : IAdviceLog
    {
        private readonly InMemoryAdviceLog _inner = new();
        private readonly object _lock = new();
        private TaskCompletionSource<AdviceLogEntry>? _nextShown;

        public Task<AdviceLogEntry> WaitForNextShownAsync(TimeSpan timeout)
        {
            TaskCompletionSource<AdviceLogEntry> tcs;
            lock (_lock)
            {
                tcs = new TaskCompletionSource<AdviceLogEntry>(TaskCreationOptions.RunContinuationsAsynchronously);
                _nextShown = tcs;
            }
            return tcs.Task.WaitAsync(timeout);
        }

        public async Task RecordAsync(string adviceId, DateTimeOffset timestampUtc, AdviceStatus status, CancellationToken ct)
        {
            await _inner.RecordAsync(adviceId, timestampUtc, status, ct).ConfigureAwait(false);
            if (status == AdviceStatus.Shown)
            {
                TaskCompletionSource<AdviceLogEntry>? tcs;
                lock (_lock)
                {
                    tcs = _nextShown;
                    _nextShown = null;
                }
                tcs?.TrySetResult(new AdviceLogEntry(adviceId, timestampUtc, status));
            }
        }

        public Task<AdviceLogEntry?> GetLatestAsync(string adviceId, CancellationToken ct) =>
            _inner.GetLatestAsync(adviceId, ct);

        public IReadOnlyList<AdviceLogEntry> GetHistorySnapshot() => _inner.GetHistorySnapshot();
    }

    [Fact]
    public async Task RunAsync_SelectsAdvicePeriodically_AndStopsCleanlyOnCancellation()
    {
        var paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(paths.Rules);
        File.WriteAllText(Path.Combine(paths.Rules, "advice.fr.json"), """
            [
              { "id": "HAB-01", "category": "habits", "text": "Premier conseil d'habitude." },
              { "id": "HAB-02", "category": "habits", "text": "Deuxième conseil d'habitude." }
            ]
            """);

        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero));
        var log = new SignalingAdviceLog();
        using var service = new AdviceService(
            new AdviceConfigProvider(paths, NullLogger<AdviceConfigProvider>.Instance),
            new FakeAuditSource(),
            new HabitCatalog(paths, NullLogger<HabitCatalog>.Instance),
            log,
            new PassthroughRephraser(),
            NullLogger<AdviceService>.Instance,
            time);

        var worker = new AdviceWorker(service, NullLogger<AdviceWorker>.Instance, TimeSpan.FromMinutes(15), time);
        using var cts = new CancellationTokenSource();

        var firstShownTask = log.WaitForNextShownAsync(TimeSpan.FromSeconds(5));
        var runTask = worker.RunAsync(cts.Token);

        // 1. Sélection immédiate au lancement avant la première attente du minuteur
        var first = await firstShownTask;
        Assert.Equal("HAB-01", first.AdviceId);

        // 2. Marquage lu + avancée simulée de 24 h : le minuteur piloté par FakeTimeProvider déclenche le tour suivant
        Assert.True(await service.MarkAsync("HAB-01", AdviceStatus.Read, CancellationToken.None));
        var secondShownTask = log.WaitForNextShownAsync(TimeSpan.FromSeconds(5));
        time.Advance(TimeSpan.FromHours(24));

        var second = await secondShownTask;
        Assert.Equal("HAB-02", second.AdviceId);

        // 3. Arrêt propre sur annulation
        cts.Cancel();
        await runTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Collection(log.GetHistorySnapshot(),
            e => Assert.Equal(("HAB-01", AdviceStatus.Shown), (e.AdviceId, e.Status)),
            e => Assert.Equal(("HAB-01", AdviceStatus.Read), (e.AdviceId, e.Status)),
            e => Assert.Equal(("HAB-02", AdviceStatus.Shown), (e.AdviceId, e.Status)));
    }

    public void Dispose() => _root.Dispose();
}

using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class AdviceWorkerTests : IDisposable
{
    private readonly TempRoot _root = new();

    [Fact]
    public async Task RunAsync_SelectsAdvicePeriodically_AndStopsCleanlyOnCancellation()
    {
        var paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(paths.Rules);
        File.WriteAllText(Path.Combine(paths.Rules, "advice.fr.json"), """
            [
              { "id": "HAB-01", "category": "habits", "text": "Un conseil d'habitude." }
            ]
            """);

        var time = new FakeTimeProvider();
        var log = new InMemoryAdviceLog();
        using var service = new AdviceService(
            new AdviceConfigProvider(paths, NullLogger<AdviceConfigProvider>.Instance),
            new FakeAuditSource(),
            new HabitCatalog(paths, NullLogger<HabitCatalog>.Instance),
            log,
            new PassthroughRephraser(),
            NullLogger<AdviceService>.Instance,
            time);

        var worker = new AdviceWorker(service, NullLogger<AdviceWorker>.Instance, TimeSpan.FromMilliseconds(10));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));

        await worker.RunAsync(cts.Token);

        Assert.Single(log.GetHistorySnapshot());
    }

    public void Dispose() => _root.Dispose();
}

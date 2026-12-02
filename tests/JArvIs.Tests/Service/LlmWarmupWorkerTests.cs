using JArvIs.Intelligence.Explanation;
using JArvIs.Service.Workers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class LlmWarmupWorkerTests
{
    private sealed class FakeWarmup : ILlmWarmup
    {
        private readonly Func<CancellationToken, Task<bool>> _action;

        public FakeWarmup(Func<CancellationToken, Task<bool>>? action = null) =>
            _action = action ?? (_ => Task.FromResult(true));

        public int Calls { get; private set; }

        public Task<bool> WarmupAsync(CancellationToken ct)
        {
            Calls++;
            return _action(ct);
        }
    }

    private static LlmWarmupWorker Worker(params ILlmWarmup[] warmups) =>
        new(warmups, NullLogger<LlmWarmupWorker>.Instance);

    [Fact]
    public async Task Worker_WarmsEveryProviderOnce()
    {
        var first = new FakeWarmup();
        var second = new FakeWarmup();
        var worker = Worker(first, second);

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!;
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(1, first.Calls);
        Assert.Equal(1, second.Calls);
    }

    [Fact]
    public async Task Worker_StartReturnsWithoutWaitingForTheModel()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new FakeWarmup(_ => release.Task);
        var worker = Worker(slow);

        await worker.StartAsync(CancellationToken.None);

        Assert.False(worker.ExecuteTask!.IsCompleted);

        release.SetResult(true);
        await worker.ExecuteTask;
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Worker_AFailingWarmup_DoesNotStopTheOthersNorTheService()
    {
        var failing = new FakeWarmup(_ => throw new InvalidOperationException("panne simulée"));
        var healthy = new FakeWarmup();
        var worker = Worker(failing, healthy);

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!;
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(1, healthy.Calls);
    }

    [Fact]
    public async Task Worker_StoppingTheService_CancelsThePendingWarmup()
    {
        var waiting = new FakeWarmup(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return true;
        });
        var worker = Worker(waiting);

        await worker.StartAsync(CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);

        Assert.True(worker.ExecuteTask!.IsCompleted);
    }
}

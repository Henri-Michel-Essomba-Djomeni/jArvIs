using JArvIs.Response.Processes;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Response;

public class ProcessControllerTests
{
    private readonly ProcessController _controller = new();

    [Fact]
    public async Task Suspend_StopsTheProcess_ThenResumeRestartsIt()
    {
        using var child = new ChildProcess();
        Assert.True(await child.WaitForLinesAsync(2, TimeSpan.FromSeconds(10)), "le programme de test ne démarre pas");

        var suspended = _controller.Suspend(child.Id, child.StartUtc);
        await Task.Delay(500, CancellationToken.None);   // laisse passer la sortie déjà en transit
        var frozenAt = child.Lines;
        await Task.Delay(2500, CancellationToken.None);

        Assert.True(suspended.Success, suspended.Message);
        Assert.Equal(frozenAt, child.Lines);   // aucune nouvelle ligne pendant 2,5 s

        var resumed = _controller.Resume(child.Id, child.StartUtc);

        Assert.True(resumed.Success, resumed.Message);
        Assert.True(await child.WaitForLinesAsync(frozenAt + 1, TimeSpan.FromSeconds(10)), "le processus n'a pas repris");
    }

    [Fact]
    public async Task Suspend_WithAWrongStartDate_IsRefused_AndTheProcessKeepsRunning()
    {
        using var child = new ChildProcess();
        Assert.True(await child.WaitForLinesAsync(1, TimeSpan.FromSeconds(10)));

        var result = _controller.Suspend(child.Id, child.StartUtc.AddMinutes(-5));

        Assert.False(result.Success);
        Assert.Contains("autre programme", result.Message);
        var before = child.Lines;
        Assert.True(await child.WaitForLinesAsync(before + 1, TimeSpan.FromSeconds(10)), "le processus aurait dû continuer");
    }

    [Fact]
    public async Task Suspend_OfAProcessThatNoLongerExists_Fails()
    {
        int pid;
        DateTimeOffset start;
        using (var child = new ChildProcess())
        {
            Assert.True(await child.WaitForLinesAsync(1, TimeSpan.FromSeconds(10)));
            pid = child.Id;
            start = child.StartUtc;
        }

        var result = _controller.Suspend(pid, start);

        Assert.False(result.Success);
        Assert.Contains("introuvable", result.Message);
    }

    [Fact]
    public async Task Resume_OfAProcessThatNoLongerExists_SucceedsWithNothingToResume()
    {
        int pid;
        DateTimeOffset start;
        using (var child = new ChildProcess())
        {
            Assert.True(await child.WaitForLinesAsync(1, TimeSpan.FromSeconds(10)));
            pid = child.Id;
            start = child.StartUtc;
        }

        var result = _controller.Resume(pid, start);

        Assert.True(result.Success);
        Assert.Contains("rien à reprendre", result.Message);
    }

    [Fact]
    public async Task Terminate_StopsTheProcess()
    {
        using var child = new ChildProcess();
        Assert.True(await child.WaitForLinesAsync(1, TimeSpan.FromSeconds(10)));

        var result = _controller.Terminate(child.Id, child.StartUtc);

        Assert.True(result.Success, result.Message);
        child.WaitForExit();
        Assert.True(child.HasExited);
    }

    [Fact]
    public async Task Terminate_WithAWrongStartDate_IsRefused_AndTheProcessSurvives()
    {
        using var child = new ChildProcess();
        Assert.True(await child.WaitForLinesAsync(1, TimeSpan.FromSeconds(10)));

        var result = _controller.Terminate(child.Id, child.StartUtc.AddHours(-1));

        Assert.False(result.Success);
        Assert.False(child.HasExited);
    }
}
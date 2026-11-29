using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class AdviceLogRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Add_ThenList_ReturnsTheShownEntry()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new AdviceLogRepository(temp.Db, new ManualTimeProvider());

        var id = await repo.AddAsync("update-windows", Ct);

        var entry = Assert.Single(await repo.ListAsync(null, Ct));
        Assert.Equal(id, entry.Id);
        Assert.Equal("update-windows", entry.AdviceId);
        Assert.Equal(AdviceStatus.Shown, entry.Status);
        Assert.Null(entry.RespondedAt);
    }

    [Fact]
    public async Task SetStatus_Read_StampsRespondedAt_UnknownIdReturnsFalse_InvalidStatusThrows()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new AdviceLogRepository(temp.Db, new ManualTimeProvider());
        var id = await repo.AddAsync("backup", Ct);

        Assert.True(await repo.SetStatusAsync(id, AdviceStatus.Read, Ct));
        Assert.False(await repo.SetStatusAsync(Guid.NewGuid(), AdviceStatus.Read, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.SetStatusAsync(id, "bof", Ct));

        var entry = Assert.Single(await repo.ListAsync(null, Ct));
        Assert.Equal(AdviceStatus.Read, entry.Status);
        Assert.NotNull(entry.RespondedAt);
    }

    [Fact]
    public async Task ListIgnoredSince_KeepsOnlyAdviceIgnoredWithinTheWindow()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var time = new ManualTimeProvider();
        var repo = new AdviceLogRepository(temp.Db, time);

        time.Advance(TimeSpan.FromDays(-8));
        var old = await repo.AddAsync("update-windows", Ct);
        await repo.SetStatusAsync(old, AdviceStatus.Ignored, Ct);

        time.Advance(TimeSpan.FromDays(5));
        var recent = await repo.AddAsync("backup", Ct);
        await repo.SetStatusAsync(recent, AdviceStatus.Ignored, Ct);

        time.Advance(TimeSpan.FromDays(3));
        var read = await repo.AddAsync("password", Ct);
        await repo.SetStatusAsync(read, AdviceStatus.Read, Ct);

        var ignored = await repo.ListIgnoredSinceAsync(time.GetUtcNow() - TimeSpan.FromDays(7), Ct);

        Assert.Equal(new[] { "backup" }, ignored);
    }
}
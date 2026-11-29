using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class QuarantineRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static QuarantineRecord NewRecord(DateTimeOffset at) =>
        new(Guid.NewGuid(), Guid.NewGuid(), @"C:\Users\bob\evil.exe", new string('a', 64),
            @"C:\ProgramData\jArvIs\quarantine\x.jqr", at, null);

    [Fact]
    public async Task Add_ThenGet_RoundTrips()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new QuarantineRepository(temp.Db);
        var record = NewRecord(DateTimeOffset.UtcNow);

        await repo.AddAsync(record, Ct);

        Assert.Equal(record, await repo.GetAsync(record.Id, Ct));
        Assert.Null(await repo.GetAsync(Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task List_HidesRestoredFiles_UnlessAsked_NewestFirst()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new QuarantineRepository(temp.Db);
        var start = DateTimeOffset.UtcNow;
        var older = NewRecord(start);
        var newer = NewRecord(start.AddMinutes(1));
        await repo.AddAsync(older, Ct);
        await repo.AddAsync(newer, Ct);

        Assert.True(await repo.MarkRestoredAsync(older.Id, start.AddMinutes(2), Ct));

        Assert.Equal(new[] { newer.Id }, (await repo.ListAsync(false, Ct)).Select(r => r.Id));
        Assert.Equal(new[] { newer.Id, older.Id }, (await repo.ListAsync(true, Ct)).Select(r => r.Id));
    }

    [Fact]
    public async Task MarkRestored_WorksOnce_AndFailsForUnknownEntries()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new QuarantineRepository(temp.Db);
        var record = NewRecord(DateTimeOffset.UtcNow);
        await repo.AddAsync(record, Ct);

        Assert.True(await repo.MarkRestoredAsync(record.Id, DateTimeOffset.UtcNow, Ct));
        Assert.False(await repo.MarkRestoredAsync(record.Id, DateTimeOffset.UtcNow, Ct));
        Assert.False(await repo.MarkRestoredAsync(Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));
    }
}
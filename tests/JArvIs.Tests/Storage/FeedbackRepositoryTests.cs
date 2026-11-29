using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class FeedbackRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static FeedbackEntry Entry(DateTimeOffset at, string verdict = FeedbackVerdict.FalsePositive) =>
        new(Guid.NewGuid(), Guid.NewGuid(), at, verdict, "note");

    [Fact]
    public async Task Add_ThenList_RoundTripsInChronologicalOrder_AndFiltersBySince()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new FeedbackRepository(temp.Db);
        var start = DateTimeOffset.UtcNow;
        var old = Entry(start.AddDays(-2), FeedbackVerdict.ConfirmedThreat);
        var recent = Entry(start);
        await repo.AddAsync(recent, Ct);
        await repo.AddAsync(old, Ct);

        var all = await repo.ListAsync(null, Ct);
        var since = await repo.ListAsync(start.AddDays(-1), Ct);

        Assert.Equal(new[] { old, recent }, all);
        Assert.Equal(recent, Assert.Single(since));
    }

    [Fact]
    public async Task Add_WithUnknownVerdict_Throws()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new FeedbackRepository(temp.Db);

        await Assert.ThrowsAsync<ArgumentException>(() => repo.AddAsync(Entry(DateTimeOffset.UtcNow, "bof"), Ct));
    }
}
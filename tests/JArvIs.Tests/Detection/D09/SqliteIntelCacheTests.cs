using JArvIs.Core.Storage;
using JArvIs.Detection.D09;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D09;

public sealed class SqliteIntelCacheTests : IDisposable
{
    private readonly TempDatabase _tempDb = new();

    private async Task<SqliteIntelCache> CreateCacheAsync(FakeTimeProvider time)
    {
        await new Migrator(_tempDb.Db).MigrateAsync(CancellationToken.None);
        return new SqliteIntelCache(_tempDb.Db, NullLogger<SqliteIntelCache>.Instance, time);
    }

    [Fact]
    public async Task SetAndTryGet_PersistsVerdictScoreAndStats()
    {
        var time = new FakeTimeProvider();
        var cache = await CreateCacheAsync(time);
        var expected = new IntelResult(IntelVerdict.Bad, MaliciousCount: 12, SuspiciousCount: 2, TotalEngines: 65);

        await cache.SetAsync("hash", "deadbeef", expected, CancellationToken.None);
        var actual = await cache.TryGetAsync("hash", "deadbeef", CancellationToken.None);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task UnknownEntry_ExpiresAfterOneHour()
    {
        var time = new FakeTimeProvider();
        var cache = await CreateCacheAsync(time);
        await cache.SetAsync("hash", "never-seen", new IntelResult(IntelVerdict.Unknown, 0, 0, 0), CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(59));
        Assert.NotNull(await cache.TryGetAsync("hash", "never-seen", CancellationToken.None));

        time.Advance(TimeSpan.FromMinutes(2)); // 61 min total
        Assert.Null(await cache.TryGetAsync("hash", "never-seen", CancellationToken.None));
    }

    [Theory]
    [InlineData(IntelVerdict.Clean, 0, 0, 45)]
    [InlineData(IntelVerdict.Suspicious, 2, 1, 50)]
    [InlineData(IntelVerdict.Bad, 10, 0, 60)]
    public async Task KnownVerdicts_ExpireAfterTwentyFourHours(
        IntelVerdict verdict, int malicious, int suspicious, int total)
    {
        var time = new FakeTimeProvider();
        var cache = await CreateCacheAsync(time);
        var indicator = $"item-{verdict}";
        await cache.SetAsync("ip", indicator, new IntelResult(verdict, malicious, suspicious, total), CancellationToken.None);

        time.Advance(TimeSpan.FromHours(23).Add(TimeSpan.FromMinutes(59)));
        var stillValid = await cache.TryGetAsync("ip", indicator, CancellationToken.None);
        Assert.NotNull(stillValid);
        Assert.Equal(verdict, stillValid!.Verdict);

        time.Advance(TimeSpan.FromMinutes(2)); // 24 h 01 min total
        Assert.Null(await cache.TryGetAsync("ip", indicator, CancellationToken.None));
    }

    public void Dispose() => _tempDb.Dispose();
}

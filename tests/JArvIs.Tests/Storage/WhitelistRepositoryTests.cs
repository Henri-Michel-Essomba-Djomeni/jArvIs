using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class WhitelistRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    [Fact]
    public async Task Add_ThenContains_IgnoresCaseAndSpaces_AndDuplicatesAreHarmless()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new WhitelistRepository(temp.Db, new ManualTimeProvider());

        await repo.AddAsync("  " + HashA.ToUpperInvariant() + " ", "test", Ct);
        await repo.AddAsync(HashA, "doublon", Ct);

        Assert.True(await repo.ContainsAsync(HashA, Ct));
        Assert.False(await repo.ContainsAsync(HashB, Ct));
    }

    [Fact]
    public async Task AddRange_AddsAllHashes()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new WhitelistRepository(temp.Db, new ManualTimeProvider());

        await repo.AddRangeAsync(new[] { (HashA, "un"), (HashB, "deux") }, Ct);

        Assert.True(await repo.ContainsAsync(HashA, Ct));
        Assert.True(await repo.ContainsAsync(HashB, Ct));
    }

    [Fact]
    public async Task AddRange_WithOneInvalidHash_WritesNothing()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new WhitelistRepository(temp.Db, new ManualTimeProvider());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.AddRangeAsync(new[] { (HashA, "valide"), ("pas-un-hash", "invalide") }, Ct));

        Assert.False(await repo.ContainsAsync(HashA, Ct));
    }

    [Fact]
    public async Task Contains_WithInvalidHash_Throws()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new WhitelistRepository(temp.Db, new ManualTimeProvider());

        await Assert.ThrowsAsync<ArgumentException>(() => repo.ContainsAsync("zzz", Ct));
    }
}
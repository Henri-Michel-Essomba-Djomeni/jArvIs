using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class CacheRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static readonly DateTimeOffset Mtime = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    [Fact]
    public async Task Hash_RoundTrip_IgnoresPathCase_AndMissesWhenSizeOrDateChange()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new CacheRepository(temp.Db);

        await repo.SetHashAsync(@"C:\Temp\A.exe", 1024, Mtime, HashA, Ct);

        Assert.Equal(HashA, await repo.GetHashAsync(@"C:\Temp\A.exe", 1024, Mtime, Ct));
        Assert.Equal(HashA, await repo.GetHashAsync(@"c:\temp\a.exe", 1024, Mtime, Ct));
        Assert.Null(await repo.GetHashAsync(@"C:\Temp\A.exe", 1025, Mtime, Ct));
        Assert.Null(await repo.GetHashAsync(@"C:\Temp\A.exe", 1024, Mtime.AddSeconds(1), Ct));
    }

    [Fact]
    public async Task Hash_NewVersionOfTheFile_ReplacesTheOldRow()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new CacheRepository(temp.Db);

        await repo.SetHashAsync(@"C:\Temp\A.exe", 1, Mtime, HashA, Ct);
        await repo.SetHashAsync(@"C:\Temp\A.exe", 2, Mtime.AddMinutes(1), HashB, Ct);

        Assert.Null(await repo.GetHashAsync(@"C:\Temp\A.exe", 1, Mtime, Ct));
        Assert.Equal(HashB, await repo.GetHashAsync(@"C:\Temp\A.exe", 2, Mtime.AddMinutes(1), Ct));
    }
} 
using JArvIs.Core.Storage;

namespace JArvIs.Tests.Helpers;

internal static class TestStorage
{
    public static async Task<TempDatabase> CreateMigratedAsync()
    {
        var temp = new TempDatabase();
        await new Migrator(temp.Db).MigrateAsync(CancellationToken.None);
        return temp;
    }
}
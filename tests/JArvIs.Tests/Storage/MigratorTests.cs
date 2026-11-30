using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class MigratorTests
{
    private static readonly string[] ExpectedTables =
    {
        "schema_version", "journal", "incidents", "events", "findings", "actions", "quarantine",
        "pending_confirmations", "feedback", "whitelist", "hash_cache", "intel_cache",
        "recovery_secrets", "recovery_codes", "recovery_attempts", "advice_log"
    };

    [Fact]
    public async Task Migrate_OnEmptyDatabase_CreatesAllTables()
    {
        using var temp = new TempDatabase();

        await new Migrator(temp.Db).MigrateAsync(CancellationToken.None);

        var tables = await temp.Db.ReadAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
            var names = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync(CancellationToken.None);
            while (await reader.ReadAsync(CancellationToken.None)) names.Add(reader.GetString(0));
            return names;
        }, CancellationToken.None);

        foreach (var expected in ExpectedTables)
            Assert.Contains(expected, tables);
    }

    [Fact]
    public async Task Migrate_SecondRun_DoesNothing()
    {
        using var temp = new TempDatabase();
        var migrator = new Migrator(temp.Db);

        await migrator.MigrateAsync(CancellationToken.None);
        await migrator.MigrateAsync(CancellationToken.None);   // un CREATE TABLE rejoué ferait échouer ce test

        Assert.Equal(2, await migrator.GetVersionAsync(CancellationToken.None));
    }
}
using Microsoft.Data.Sqlite;

namespace JArvIs.Core.Storage;

/// <summary>Applique les scripts NNN_*.sql embarqués dont le numéro dépasse schema_version.</summary>
public sealed class Migrator
{
    private const string Marker = ".Migrations.";
    private readonly Database _db;

    public Migrator(Database db) => _db = db;

    public Task<int> GetVersionAsync(CancellationToken ct) =>
        _db.ReadAsync(conn => ReadVersionAsync(conn, ct), ct);

    public async Task MigrateAsync(CancellationToken ct)
    {
        var scripts = LoadScripts();
        if (scripts.Count == 0)
            throw new InvalidOperationException("Aucun script de migration embarqué : vérifier l'EmbeddedResource du csproj.");

        await _db.WriteAsync(async conn =>
        {
            var current = await ReadVersionAsync(conn, ct);
            foreach (var script in scripts.Where(s => s.Number > current))
            {
                await using var transaction = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

                await using (var run = conn.CreateCommand())
                {
                    run.Transaction = transaction;
                    run.CommandText = script.Sql;
                    await run.ExecuteNonQueryAsync(ct);
                }

                await using (var stamp = conn.CreateCommand())
                {
                    stamp.Transaction = transaction;
                    stamp.CommandText = "UPDATE schema_version SET version = $version";
                    stamp.Parameters.AddWithValue("$version", script.Number);
                    await stamp.ExecuteNonQueryAsync(ct);
                }

                await transaction.CommitAsync(ct);
            }
        }, ct);
    }

    private static async Task<int> ReadVersionAsync(SqliteConnection conn, CancellationToken ct)
    {
        await using var exists = conn.CreateCommand();
        exists.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'schema_version'";
        if (Convert.ToInt32(await exists.ExecuteScalarAsync(ct)) == 0) return 0;

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static List<(int Number, string Sql)> LoadScripts()
    {
        var assembly = typeof(Migrator).Assembly;
        var scripts = new List<(int Number, string Sql)>();

        foreach (var resource in assembly.GetManifestResourceNames())
        {
            var index = resource.IndexOf(Marker, StringComparison.Ordinal);
            if (index < 0 || !resource.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)) continue;

            var fileName = resource[(index + Marker.Length)..];
            var digits = new string(fileName.TakeWhile(char.IsDigit).ToArray());
            if (digits.Length == 0) continue;

            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            scripts.Add((int.Parse(digits), reader.ReadToEnd()));
        }

        return scripts.OrderBy(s => s.Number).ToList();
    }
}
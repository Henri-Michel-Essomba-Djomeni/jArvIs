namespace JArvIs.Core.Storage;

public sealed class CacheRepository : ICacheRepository
{
    private readonly Database _db;

    public CacheRepository(Database db) => _db = db;

    public Task<string?> GetHashAsync(string path, long size, DateTimeOffset mtimeUtc, CancellationToken ct) =>
        _db.ReadAsync<string?>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT sha256 FROM hash_cache WHERE path = $path AND size = $size AND mtime_utc = $mtime";
            cmd.Parameters.AddWithValue("$path", Key(path));
            cmd.Parameters.AddWithValue("$size", size);
            cmd.Parameters.AddWithValue("$mtime", SqliteFormat.Iso(mtimeUtc));
            return await cmd.ExecuteScalarAsync(ct) as string;
        }, ct);

    public Task SetHashAsync(string path, long size, DateTimeOffset mtimeUtc, string sha256, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            var key = Key(path);
            var mtime = SqliteFormat.Iso(mtimeUtc);

            // Une seule ligne par chemin : l'ancienne version du fichier n'a plus d'intérêt.
            await using (var clean = conn.CreateCommand())
            {
                clean.CommandText = "DELETE FROM hash_cache WHERE path = $path AND NOT (size = $size AND mtime_utc = $mtime)";
                clean.Parameters.AddWithValue("$path", key);
                clean.Parameters.AddWithValue("$size", size);
                clean.Parameters.AddWithValue("$mtime", mtime);
                await clean.ExecuteNonQueryAsync(ct);
            }

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO hash_cache (path, size, mtime_utc, sha256) VALUES ($path, $size, $mtime, $sha)
                ON CONFLICT(path, size, mtime_utc) DO UPDATE SET sha256 = $sha
                """;
            cmd.Parameters.AddWithValue("$path", key);
            cmd.Parameters.AddWithValue("$size", size);
            cmd.Parameters.AddWithValue("$mtime", mtime);
            cmd.Parameters.AddWithValue("$sha", sha256);
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    // Les chemins se comparent sans tenir compte de la casse.
    private static string Key(string value) => value.Trim().ToLowerInvariant();
}
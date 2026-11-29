using Microsoft.Data.Sqlite;

namespace JArvIs.Core.Storage;

public sealed class WhitelistRepository : IWhitelistRepository
{
    private readonly Database _db;
    private readonly TimeProvider _time;

    public WhitelistRepository(Database db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public Task AddAsync(string sha256, string reason, CancellationToken ct) =>
        AddRangeAsync(new[] { (Sha256: sha256, Reason: reason) }, ct);

    public async Task AddRangeAsync(IEnumerable<(string Sha256, string Reason)> items, CancellationToken ct)
    {
        // Validation avant toute écriture : un hash invalide n'enregistre rien.
        var prepared = items.Select(i => (Sha: Sha256Format.Normalize(i.Sha256), i.Reason)).ToList();
        if (prepared.Count == 0) return;

        var now = SqliteFormat.Iso(_time.GetUtcNow());
        await _db.WriteAsync(async conn =>
        {
            await using var transaction = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "INSERT INTO whitelist (sha256, added_at, reason) VALUES ($sha, $at, $reason) ON CONFLICT(sha256) DO NOTHING";
            var sha = cmd.Parameters.Add("$sha", SqliteType.Text);
            var at = cmd.Parameters.Add("$at", SqliteType.Text);
            var why = cmd.Parameters.Add("$reason", SqliteType.Text);
            at.Value = now;

            foreach (var (hash, reason) in prepared)
            {
                sha.Value = hash;
                why.Value = reason;
                await cmd.ExecuteNonQueryAsync(ct);
            }
            await transaction.CommitAsync(ct);
        }, ct);
    }

    public Task<bool> ContainsAsync(string sha256, CancellationToken ct)
    {
        var normalized = Sha256Format.Normalize(sha256);
        return _db.ReadAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM whitelist WHERE sha256 = $sha";
            cmd.Parameters.AddWithValue("$sha", normalized);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
        }, ct);
    }
}
using System.Data.Common;

namespace JArvIs.Core.Storage;

public sealed class QuarantineRepository : IQuarantineRepository
{
    private const string Columns = "id, incident_id, original_path, sha256, stored_path, quarantined_at, restored_at";

    private readonly Database _db;

    public QuarantineRepository(Database db) => _db = db;

    public Task AddAsync(QuarantineRecord record, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"INSERT INTO quarantine ({Columns}) VALUES ($id, $incident, $original, $sha, $stored, $at, $restored)";
            cmd.Parameters.AddWithValue("$id", record.Id.ToString());
            cmd.Parameters.AddWithValue("$incident", SqliteFormat.OrNull(record.IncidentId?.ToString()));
            cmd.Parameters.AddWithValue("$original", record.OriginalPath);
            cmd.Parameters.AddWithValue("$sha", record.Sha256);
            cmd.Parameters.AddWithValue("$stored", record.StoredPath);
            cmd.Parameters.AddWithValue("$at", SqliteFormat.Iso(record.QuarantinedAt));
            cmd.Parameters.AddWithValue("$restored", SqliteFormat.OrNull(record.RestoredAt));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task<QuarantineRecord?> GetAsync(Guid id, CancellationToken ct) =>
        _db.ReadAsync<QuarantineRecord?>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {Columns} FROM quarantine WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id.ToString());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct) ? Read(reader) : null;
        }, ct);

    public Task<IReadOnlyList<QuarantineRecord>> ListAsync(bool includeRestored, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<QuarantineRecord>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {Columns} FROM quarantine WHERE ($all = 1 OR restored_at IS NULL) ORDER BY quarantined_at DESC, id";
            cmd.Parameters.AddWithValue("$all", includeRestored ? 1 : 0);
            var list = new List<QuarantineRecord>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) list.Add(Read(reader));
            return list;
        }, ct);

    public async Task<bool> MarkRestoredAsync(Guid id, DateTimeOffset restoredAt, CancellationToken ct)
    {
        var updated = false;
        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE quarantine SET restored_at = $at WHERE id = $id AND restored_at IS NULL";
            cmd.Parameters.AddWithValue("$at", SqliteFormat.Iso(restoredAt));
            cmd.Parameters.AddWithValue("$id", id.ToString());
            updated = await cmd.ExecuteNonQueryAsync(ct) > 0;
        }, ct);
        return updated;
    }

    private static QuarantineRecord Read(DbDataReader reader) => new(
        reader.GetGuidText(0), reader.GetNullableGuid(1), reader.GetString(2), reader.GetString(3),
        reader.GetString(4), reader.GetDate(5), reader.GetNullableDate(6));
}
using System.Data.Common;
using JArvIs.Core.Models;

namespace JArvIs.Core.Storage;

public sealed class ActionRepository : IActionRepository
{
    private const string Columns = "id, incident_id, kind, target, executed_at, undone_at, success, message, undo_data_json";

    private readonly Database _db;

    public ActionRepository(Database db) => _db = db;

    public Task AddAsync(ActionRecord action, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"INSERT INTO actions ({Columns}) VALUES ($id, $incident, $kind, $target, $executed, $undone, $success, $message, $undo)";
            cmd.Parameters.AddWithValue("$id", action.Id.ToString());
            cmd.Parameters.AddWithValue("$incident", action.IncidentId.ToString());
            cmd.Parameters.AddWithValue("$kind", action.Kind.ToString());
            cmd.Parameters.AddWithValue("$target", action.Target);
            cmd.Parameters.AddWithValue("$executed", SqliteFormat.Iso(action.ExecutedAt));
            cmd.Parameters.AddWithValue("$undone", SqliteFormat.OrNull(action.UndoneAt));
            cmd.Parameters.AddWithValue("$success", action.Success ? 1 : 0);
            cmd.Parameters.AddWithValue("$message", action.Message);
            cmd.Parameters.AddWithValue("$undo", SqliteFormat.OrNull(action.UndoDataJson));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task<ActionRecord?> GetAsync(Guid id, CancellationToken ct) =>
        _db.ReadAsync<ActionRecord?>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {Columns} FROM actions WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id.ToString());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            return await reader.ReadAsync(ct) ? Read(reader) : null;
        }, ct);

    public async Task<bool> MarkUndoneAsync(Guid id, DateTimeOffset undoneAt, CancellationToken ct)
    {
        var updated = false;
        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE actions SET undone_at = $at WHERE id = $id AND undone_at IS NULL";
            cmd.Parameters.AddWithValue("$at", SqliteFormat.Iso(undoneAt));
            cmd.Parameters.AddWithValue("$id", id.ToString());
            updated = await cmd.ExecuteNonQueryAsync(ct) > 0;
        }, ct);
        return updated;
    }

    public Task<IReadOnlyList<ActionRecord>> ListForIncidentAsync(Guid incidentId, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<ActionRecord>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {Columns} FROM actions WHERE incident_id = $incident ORDER BY executed_at, id";
            cmd.Parameters.AddWithValue("$incident", incidentId.ToString());
            var list = new List<ActionRecord>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) list.Add(Read(reader));
            return list;
        }, ct);

    public Task<IReadOnlyList<ActionRecord>> ListUndoableAsync(ActionKind kind, DateTimeOffset executedBefore, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<ActionRecord>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT {Columns} FROM actions
                WHERE kind = $kind AND success = 1 AND undone_at IS NULL
                  AND undo_data_json IS NOT NULL AND executed_at < $before
                ORDER BY executed_at, id
                """;
            cmd.Parameters.AddWithValue("$kind", kind.ToString());
            cmd.Parameters.AddWithValue("$before", SqliteFormat.Iso(executedBefore));
            var list = new List<ActionRecord>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) list.Add(Read(reader));
            return list;
        }, ct);

    private static ActionRecord Read(DbDataReader reader) => new(
        reader.GetGuidText(0), reader.GetGuidText(1), Enum.Parse<ActionKind>(reader.GetString(2)),
        reader.GetString(3), reader.GetDate(4), reader.GetNullableDate(5), reader.GetInt32(6) == 1,
        reader.GetString(7), reader.GetNullableString(8));
}
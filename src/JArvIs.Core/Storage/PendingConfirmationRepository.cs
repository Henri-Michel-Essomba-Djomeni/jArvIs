namespace JArvIs.Core.Storage;

public sealed class PendingConfirmationRepository : IPendingConfirmationRepository
{
    private readonly Database _db;
    private readonly TimeProvider _time;

    public PendingConfirmationRepository(Database db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public Task AddAsync(Guid incidentId, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO pending_confirmations (incident_id, created_at, status)
                VALUES ($id, $now, 'pending')
                ON CONFLICT(incident_id) DO NOTHING
                """;
            cmd.Parameters.AddWithValue("$id", incidentId.ToString());
            cmd.Parameters.AddWithValue("$now", SqliteFormat.Iso(_time.GetUtcNow()));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task<IReadOnlyList<PendingConfirmation>> ListPendingAsync(CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<PendingConfirmation>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT incident_id, created_at, status FROM pending_confirmations WHERE status = 'pending' ORDER BY created_at, incident_id";
            var list = new List<PendingConfirmation>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                list.Add(new PendingConfirmation(reader.GetGuidText(0), reader.GetDate(1), reader.GetString(2)));
            return list;
        }, ct);

    public async Task<bool> SetStatusAsync(Guid incidentId, string status, CancellationToken ct)
    {
        ConfirmationStatus.EnsureValid(status);

        var updated = false;
        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE pending_confirmations SET status = $status WHERE incident_id = $id";
            cmd.Parameters.AddWithValue("$status", status);
            cmd.Parameters.AddWithValue("$id", incidentId.ToString());
            updated = await cmd.ExecuteNonQueryAsync(ct) > 0;
        }, ct);
        return updated;
    }
}
using Microsoft.Data.Sqlite;

namespace JArvIs.Core.Storage;

public sealed class MaintenanceRepository : IMaintenanceRepository
{
    public static readonly TimeSpan JournalRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan EventRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan ClosedIncidentRetention = TimeSpan.FromDays(90);

    private readonly Database _db;

    public MaintenanceRepository(Database db) => _db = db;

    public async Task<PurgeResult> PurgeAsync(DateTimeOffset now, CancellationToken ct)
    {
        int journal = 0, events = 0, incidents = 0;

        await _db.WriteAsync(async conn =>
        {
            await using var transaction = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

            async Task<int> Run(string sql, string cut)
            {
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("$cut", cut);
                return await cmd.ExecuteNonQueryAsync(ct);
            }

            journal = await Run("DELETE FROM journal WHERE ts < $cut", SqliteFormat.Iso(now - JournalRetention));

            // Les événements d'un incident encore ouvert sont gardés : son rapport en a besoin.
            events = await Run("""
                DELETE FROM events WHERE ts < $cut
                AND id NOT IN (
                    SELECT f.event_id FROM findings f
                    JOIN incidents i ON i.id = f.incident_id
                    WHERE i.closed_at IS NULL)
                """, SqliteFormat.Iso(now - EventRetention));

            var closedCut = SqliteFormat.Iso(now - ClosedIncidentRetention);
            const string closedOld = "SELECT id FROM incidents WHERE closed_at IS NOT NULL AND closed_at < $cut";
            await Run($"DELETE FROM findings WHERE incident_id IN ({closedOld})", closedCut);
            await Run($"DELETE FROM actions WHERE incident_id IN ({closedOld})", closedCut);
            await Run($"DELETE FROM pending_confirmations WHERE incident_id IN ({closedOld})", closedCut);
            incidents = await Run("DELETE FROM incidents WHERE closed_at IS NOT NULL AND closed_at < $cut", closedCut);

            await transaction.CommitAsync(ct);
        }, ct);

        return new PurgeResult(journal, events, incidents);
    }
}
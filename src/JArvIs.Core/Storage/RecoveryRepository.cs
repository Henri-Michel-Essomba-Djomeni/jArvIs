using Microsoft.Data.Sqlite;

namespace JArvIs.Core.Storage;

public sealed class RecoveryRepository : IRecoveryRepository
{
    private readonly Database _db;

    public RecoveryRepository(Database db) => _db = db;

    public Task<RecoverySecret?> GetSecretAsync(CancellationToken ct) =>
        _db.ReadAsync<RecoverySecret?>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT pin_hash, pin_salt, totp_secret_protected, enrolled_at FROM recovery_secrets WHERE id = 1";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return null;
            return new RecoverySecret(
                reader.GetFieldValue<byte[]>(0), reader.GetFieldValue<byte[]>(1),
                reader.GetFieldValue<byte[]>(2), reader.GetDate(3));
        }, ct);

    public Task ReplaceEnrollmentAsync(
        RecoverySecret secret, IReadOnlyList<(byte[] Hash, byte[] Salt)> codes, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

            await using (var delete = Command(conn, tx, "DELETE FROM recovery_secrets"))
                await delete.ExecuteNonQueryAsync(ct);
            await DeleteCodesAsync(conn, tx, ct);

            await using (var insert = Command(conn, tx, """
                INSERT INTO recovery_secrets (id, pin_hash, pin_salt, totp_secret_protected, enrolled_at)
                VALUES (1, $hash, $salt, $totp, $at)
                """))
            {
                insert.Parameters.AddWithValue("$hash", secret.PinHash);
                insert.Parameters.AddWithValue("$salt", secret.PinSalt);
                insert.Parameters.AddWithValue("$totp", secret.TotpSecretProtected);
                insert.Parameters.AddWithValue("$at", SqliteFormat.Iso(secret.EnrolledAt));
                await insert.ExecuteNonQueryAsync(ct);
            }

            await InsertCodesAsync(conn, tx, codes, ct);
            await tx.CommitAsync(ct);
        }, ct);

    public Task ReplaceCodesAsync(IReadOnlyList<(byte[] Hash, byte[] Salt)> codes, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
            await DeleteCodesAsync(conn, tx, ct);
            await InsertCodesAsync(conn, tx, codes, ct);
            await tx.CommitAsync(ct);
        }, ct);

    public Task<IReadOnlyList<RecoveryCodeRow>> ListCodesAsync(CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<RecoveryCodeRow>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, code_hash, code_salt, used_at FROM recovery_codes ORDER BY id";
            var list = new List<RecoveryCodeRow>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                list.Add(new RecoveryCodeRow(
                    reader.GetInt64(0), reader.GetFieldValue<byte[]>(1), reader.GetFieldValue<byte[]>(2),
                    reader.IsDBNull(3) ? null : reader.GetDate(3)));
            return list;
        }, ct);

    public Task<int> CountUnusedCodesAsync(CancellationToken ct) =>
        _db.ReadAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM recovery_codes WHERE used_at IS NULL";
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        }, ct);

    public async Task<bool> TryMarkCodeUsedAsync(long codeId, DateTimeOffset at, CancellationToken ct)
    {
        var changed = 0;
        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            // La condition « used_at IS NULL » rend l'opération atomique : un seul appel peut réussir.
            cmd.CommandText = "UPDATE recovery_codes SET used_at = $at WHERE id = $id AND used_at IS NULL";
            cmd.Parameters.AddWithValue("$at", SqliteFormat.Iso(at));
            cmd.Parameters.AddWithValue("$id", codeId);
            changed = await cmd.ExecuteNonQueryAsync(ct);
        }, ct);
        return changed == 1;
    }

    public Task AddAttemptAsync(RecoveryAttempt attempt, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO recovery_attempts (ts, method, success) VALUES ($ts, $method, $success)";
            cmd.Parameters.AddWithValue("$ts", SqliteFormat.Iso(attempt.Timestamp));
            cmd.Parameters.AddWithValue("$method", attempt.Method);
            cmd.Parameters.AddWithValue("$success", attempt.Success ? 1 : 0);
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task<IReadOnlyList<RecoveryAttempt>> ListAttemptsSinceAsync(DateTimeOffset since, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<RecoveryAttempt>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT ts, method, success FROM recovery_attempts WHERE ts >= $since ORDER BY ts, id";
            cmd.Parameters.AddWithValue("$since", SqliteFormat.Iso(since));
            var list = new List<RecoveryAttempt>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                list.Add(new RecoveryAttempt(reader.GetDate(0), reader.GetString(1), reader.GetInt32(2) != 0));
            return list;
        }, ct);

    // ---- Aides ----

    private static SqliteCommand Command(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        return cmd;
    }

    private static async Task DeleteCodesAsync(SqliteConnection conn, SqliteTransaction tx, CancellationToken ct)
    {
        await using var delete = Command(conn, tx, "DELETE FROM recovery_codes");
        await delete.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertCodesAsync(
        SqliteConnection conn, SqliteTransaction tx, IReadOnlyList<(byte[] Hash, byte[] Salt)> codes, CancellationToken ct)
    {
        foreach (var (hash, salt) in codes)
        {
            await using var insert = Command(conn, tx,
                "INSERT INTO recovery_codes (code_hash, code_salt, used_at) VALUES ($hash, $salt, NULL)");
            insert.Parameters.AddWithValue("$hash", hash);
            insert.Parameters.AddWithValue("$salt", salt);
            await insert.ExecuteNonQueryAsync(ct);
        }
    }
}
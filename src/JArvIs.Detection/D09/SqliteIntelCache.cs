using System.Globalization;
using System.Text.Json;
using JArvIs.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D09;

/// <summary>Cache SQLite des verdicts de réputation appuyé sur la table intel_cache.</summary>
public sealed class SqliteIntelCache : IIntelCache
{
    private static readonly TimeSpan KnownTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan UnknownTtl = TimeSpan.FromHours(1);

    private readonly Database _database;
    private readonly ILogger<SqliteIntelCache> _logger;
    private readonly TimeProvider _timeProvider;

    public SqliteIntelCache(
        Database database,
        ILogger<SqliteIntelCache> logger,
        TimeProvider? timeProvider = null)
    {
        _database = database;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IntelResult?> TryGetAsync(string kind, string indicator, CancellationToken ct)
    {
        try
        {
            return await _database.ReadAsync(async conn =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText =
                    "SELECT verdict, score, fetched_at, raw_json FROM intel_cache WHERE kind = $k AND indicator = $i;";
                cmd.Parameters.AddWithValue("$k", kind);
                cmd.Parameters.AddWithValue("$i", indicator);

                await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                    return null;

                var verdictText = reader.GetString(0);
                var score = reader.GetInt32(1);
                var fetchedAt = DateTimeOffset.Parse(
                    reader.GetString(2),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind);
                var rawJson = reader.IsDBNull(3) ? null : reader.GetString(3);

                if (!Enum.TryParse<IntelVerdict>(verdictText, ignoreCase: true, out var verdict))
                    return null;

                var ttl = verdict == IntelVerdict.Unknown ? UnknownTtl : KnownTtl;
                var now = _timeProvider.GetUtcNow().ToUniversalTime();
                if (now - fetchedAt >= ttl)
                    return null;

                return BuildResult(verdict, score, rawJson);
            }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D09 : erreur de lecture du cache pour {Kind}/{Indicateur}.", kind, indicator);
            return null;
        }
    }

    public async Task SetAsync(string kind, string indicator, IntelResult result, CancellationToken ct)
    {
        try
        {
            var rawJson = JsonSerializer.Serialize(new
            {
                result.MaliciousCount,
                result.SuspiciousCount,
                result.TotalEngines
            });
            var nowIso = _timeProvider.GetUtcNow().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

            await _database.WriteAsync(async conn =>
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO intel_cache (kind, indicator, verdict, score, fetched_at, raw_json)
                    VALUES ($k, $i, $v, $s, $t, $r)
                    ON CONFLICT (kind, indicator) DO UPDATE
                    SET verdict = excluded.verdict,
                        score = excluded.score,
                        fetched_at = excluded.fetched_at,
                        raw_json = excluded.raw_json;
                    """;
                cmd.Parameters.AddWithValue("$k", kind);
                cmd.Parameters.AddWithValue("$i", indicator);
                cmd.Parameters.AddWithValue("$v", result.Verdict.ToString().ToLowerInvariant());
                cmd.Parameters.AddWithValue("$s", result.MaliciousCount);
                cmd.Parameters.AddWithValue("$t", nowIso);
                cmd.Parameters.AddWithValue("$r", rawJson);

                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D09 : erreur d'écriture du cache pour {Kind}/{Indicateur}.", kind, indicator);
        }
    }

    private static IntelResult BuildResult(IntelVerdict verdict, int score, string? rawJson)
    {
        int suspicious = 0;
        int total = 0;

        if (!string.IsNullOrEmpty(rawJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawJson);
                var root = doc.RootElement;
                if (root.TryGetProperty("SuspiciousCount", out var s)) suspicious = s.GetInt32();
                if (root.TryGetProperty("TotalEngines", out var t)) total = t.GetInt32();
            }
            catch (JsonException)
            {
                // Données JSON annexes corrompues : on conserve verdict et score.
            }
        }

        return new IntelResult(verdict, score, suspicious, total);
    }
}

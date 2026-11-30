using System.Collections.Concurrent;
using JArvIs.Core.Paths;
using Microsoft.Data.Sqlite;

namespace JArvIs.Core.Storage;

/// <summary>
/// Une connexion par opération, jamais partagée entre threads. Les écritures d'une même base passent par
/// un verrou unique (SQLite n'accepte qu'un écrivain à la fois) ; deux bases différentes ne s'attendent pas.
/// </summary>
public sealed class Database
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteLocks = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock;

    public Database(JArvIsPaths paths) : this(paths.DbFile, createDirectory: false) { }

    private Database(string dbFile, bool createDirectory)
    {
        var fullPath = Path.GetFullPath(dbFile);
        if (createDirectory)
        {
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        }

        _writeLock = WriteLocks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
    }

    /// <summary>Base dans un fichier précis (tests, outils) ; crée le dossier parent.</summary>
    public static Database ForFile(string dbFile) => new(dbFile, createDirectory: true);

    public async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var pragmas = connection.CreateCommand();
            pragmas.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON;";
            await pragmas.ExecuteNonQueryAsync(ct);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<T> ReadAsync<T>(Func<SqliteConnection, Task<T>> work, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        return await work(connection);
    }

    public async Task WriteAsync(Func<SqliteConnection, Task> work, CancellationToken ct)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var connection = await OpenAsync(ct);
            await work(connection);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
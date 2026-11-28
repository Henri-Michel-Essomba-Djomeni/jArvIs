using JArvIs.Core.Paths;
using Microsoft.Data.Sqlite;

namespace JArvIs.Core.Storage;

/// <summary>
/// Une connexion par opération, jamais partagée entre threads. Les écritures passent par un
/// verrou unique, car SQLite n'accepte qu'un écrivain à la fois.
/// </summary>
public sealed class Database
{
    private static readonly SemaphoreSlim WriteLock = new(1, 1);

    private readonly string _connectionString;

    public Database(JArvIsPaths paths) : this(paths.DbFile, createDirectory: false) { }

    private Database(string dbFile, bool createDirectory)
    {
        if (createDirectory)
        {
            var directory = Path.GetDirectoryName(dbFile);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbFile,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false   // pas de fichier gardé ouvert : simplifie les tests et la maintenance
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
        await WriteLock.WaitAsync(ct);
        try
        {
            await using var connection = await OpenAsync(ct);
            await work(connection);
        }
        finally
        {
            WriteLock.Release();
        }
    }
}
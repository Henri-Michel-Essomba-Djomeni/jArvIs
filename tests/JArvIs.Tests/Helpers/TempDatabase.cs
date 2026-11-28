using JArvIs.Core.Storage;
using Microsoft.Data.Sqlite;

namespace JArvIs.Tests.Helpers;

/// <summary>Base SQLite jetable dans un dossier temporaire.</summary>
internal sealed class TempDatabase : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "jarvis-tests-" + Guid.NewGuid().ToString("N"));

    public Database Db { get; }

    public TempDatabase() => Db = Database.ForFile(Path.Combine(_directory, "jarvis.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();   // libère les fichiers avant le nettoyage
        try { Directory.Delete(_directory, recursive: true); }
        catch (IOException) { /* nettoyage au mieux */ }
    }
}
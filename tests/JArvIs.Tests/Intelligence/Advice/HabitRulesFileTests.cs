using System.Text.Json;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Advice;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Advice;

public sealed class HabitRulesFileTests
{
    private sealed record RawHabitEntry(string? Id, string? Category, string? Text);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JArvIs.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void RepositoryAdviceFrJson_IsValidHasUniqueIdsAndNoLinks()
    {
        var repoRoot = FindRepoRoot();
        var filePath = Path.Combine(new JArvIsPaths(repoRoot).Rules, "advice.fr.json");
        Assert.True(File.Exists(filePath));

        var entries = JsonSerializer.Deserialize<List<RawHabitEntry>>(
            File.ReadAllText(filePath),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(entries);
        Assert.True(entries!.Count >= 18, $"Attendu ~20 conseils, trouvé {entries.Count}.");

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Id));
            Assert.True(seenIds.Add(entry.Id!), $"Identifiant en double : {entry.Id}");
            Assert.Equal("habits", entry.Category);
            Assert.False(string.IsNullOrWhiteSpace(entry.Text));
            Assert.DoesNotContain("http://", entry.Text!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("https://", entry.Text!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("www.", entry.Text!, StringComparison.OrdinalIgnoreCase);
        }

        var catalog = new HabitCatalog(new JArvIsPaths(repoRoot), NullLogger<HabitCatalog>.Instance);
        Assert.Equal(entries.Count, catalog.GetAll().Count);
    }

    [Fact]
    public void HabitCatalog_IgnoresDuplicatesNonHabits_AndReloadsOnChange()
    {
        using var root = new TempRoot();
        var paths = new JArvIsPaths(root.Path);
        Directory.CreateDirectory(paths.Rules);
        var filePath = Path.Combine(paths.Rules, "advice.fr.json");

        File.WriteAllText(filePath, """
            [
              { "id": "HAB-1", "category": "habits", "text": "Premier conseil." },
              { "id": "HAB-1", "category": "habits", "text": "Doublon ignoré." },
              { "id": "AUD-X", "category": "audit", "text": "Audit ne doit pas figurer ici." },
              { "id": "HAB-2", "category": "habits", "text": "Deuxième conseil." }
            ]
            """);

        var catalog = new HabitCatalog(paths, NullLogger<HabitCatalog>.Instance);
        var initial = catalog.GetAll();

        Assert.Collection(initial,
            c => Assert.Equal("HAB-1", c.Id),
            c => Assert.Equal("HAB-2", c.Id));

        File.WriteAllText(filePath, """
            [
              { "id": "HAB-3", "category": "habits", "text": "Troisième conseil." }
            ]
            """);
        File.SetLastWriteTimeUtc(filePath, DateTime.UtcNow.AddMinutes(1));

        var reloaded = catalog.GetAll();
        Assert.Equal("HAB-3", Assert.Single(reloaded).Id);
    }
}

using System.Security.Cryptography;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Response.Quarantine;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Response;

public class QuarantineStoreTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _db;
        private readonly TempRoot _root = new();

        public Rig(TempDatabase db, long maxFileBytes = QuarantineStore.DefaultMaxFileBytes)
        {
            _db = db;
            Paths = new JArvIsPaths(_root.Path);
            Paths.EnsureCreated(applyPermissions: false);
            Time = new ManualTimeProvider();
            Repository = new QuarantineRepository(db.Db);
            Store = new QuarantineStore(Paths, Repository, new FakeQuarantineKeyStore(), Time,
                NullLogger<QuarantineStore>.Instance, maxFileBytes);
            WorkDir = Path.Combine(_root.Path, "work");
            Directory.CreateDirectory(WorkDir);
        }

        public JArvIsPaths Paths { get; }
        public ManualTimeProvider Time { get; }
        public QuarantineRepository Repository { get; }
        public QuarantineStore Store { get; }
        public string WorkDir { get; }

        public string NewFile(string name, string content)
        {
            var path = Path.Combine(WorkDir, name);
            File.WriteAllText(path, content);
            return path;
        }

        public string JqrPath(Guid id) => Path.Combine(Paths.Quarantine, $"{id}.jqr");

        public void Dispose()
        {
            _root.Dispose();
            _db.Dispose();
        }
    }

    private static async Task<Rig> NewRigAsync(long maxFileBytes = QuarantineStore.DefaultMaxFileBytes) =>
        new(await TestStorage.CreateMigratedAsync(), maxFileBytes);

    private static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task IsolateThenRestore_GivesTheSameFileBack_AndTheOriginalIsAbsentInBetween()
    {
        using var rig = await NewRigAsync();
        var file = rig.NewFile("evil.exe", "contenu de test");
        var sha = Sha(file);

        var isolated = await rig.Store.IsolateAsync(file, Guid.NewGuid(), Ct);

        Assert.True(isolated.Success);
        Assert.Equal(sha, isolated.Sha256);
        Assert.False(File.Exists(file));
        var id = isolated.QuarantineId!.Value;
        Assert.True(File.Exists(rig.JqrPath(id)));
        Assert.False(File.Exists(Path.Combine(rig.Paths.Quarantine, $"{id}.raw")));
        Assert.Null((await rig.Repository.GetAsync(id, Ct))!.RestoredAt);

        var restored = await rig.Store.RestoreAsync(id, Ct);

        Assert.True(restored.Success);
        Assert.Equal(file, restored.RestoredPath);
        Assert.Equal(sha, Sha(file));
        Assert.NotNull((await rig.Repository.GetAsync(id, Ct))!.RestoredAt);
        Assert.False((await rig.Store.RestoreAsync(id, Ct)).Success);   // déjà restauré
    }

    [Fact]
    public async Task Restore_WhenTheOriginalPathIsTaken_UsesTheAlternativeName()
    {
        using var rig = await NewRigAsync();
        var file = rig.NewFile("report.docx", "ancien contenu");
        var isolated = await rig.Store.IsolateAsync(file, null, Ct);
        File.WriteAllText(file, "nouveau fichier");

        var restored = await rig.Store.RestoreAsync(isolated.QuarantineId!.Value, Ct);

        Assert.True(restored.Success);
        Assert.Equal(file + ".restauré-20261128120000", restored.RestoredPath);
        Assert.Equal("nouveau fichier", File.ReadAllText(file));
        Assert.Equal("ancien contenu", File.ReadAllText(restored.RestoredPath!));
    }

    [Fact]
    public async Task AlteredJqr_FailsCleanly_AndRestoresNothing()
    {
        using var rig = await NewRigAsync();
        var file = rig.NewFile("evil.exe", "contenu de test");
        var id = (await rig.Store.IsolateAsync(file, null, Ct)).QuarantineId!.Value;
        var bytes = File.ReadAllBytes(rig.JqrPath(id));
        bytes[^1] ^= 0xFF;
        File.WriteAllBytes(rig.JqrPath(id), bytes);

        var restored = await rig.Store.RestoreAsync(id, Ct);

        Assert.False(restored.Success);
        Assert.Contains("corrompu", restored.Message);
        Assert.False(File.Exists(file));
        Assert.Null((await rig.Repository.GetAsync(id, Ct))!.RestoredAt);
    }

    [Fact]
    public async Task LockedFile_IsNotQuarantined_AndNothingIsLeftBehind()
    {
        using var rig = await NewRigAsync();
        var file = rig.NewFile("busy.exe", "contenu de test");

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = await rig.Store.IsolateAsync(file, null, Ct);

            Assert.False(result.Success);
            Assert.Contains("verrouillé", result.Message);
        }

        Assert.True(File.Exists(file));
        Assert.Empty(Directory.GetFiles(rig.Paths.Quarantine));
        Assert.Empty(await rig.Repository.ListAsync(true, Ct));
    }

    [Fact]
    public async Task FileOverTheSizeLimit_IsRefused_AndLeftUntouched()
    {
        using var rig = await NewRigAsync(maxFileBytes: 5);
        var file = rig.NewFile("big.bin", "plus de cinq octets");

        var result = await rig.Store.IsolateAsync(file, null, Ct);

        Assert.False(result.Success);
        Assert.Contains("volumineux", result.Message);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task MissingFile_IsReported()
    {
        using var rig = await NewRigAsync();

        var result = await rig.Store.IsolateAsync(Path.Combine(rig.WorkDir, "absent.exe"), null, Ct);

        Assert.False(result.Success);
        Assert.Contains("introuvable", result.Message);
    }
}
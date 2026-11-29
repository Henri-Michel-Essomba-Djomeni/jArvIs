using System.Security.Cryptography;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response;
using JArvIs.Response.Quarantine;
using JArvIs.Response.Safety;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Response;

public class QuarantineEndToEndTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Responder_QuarantinesAFile_ThenUndoRestoresItIdentically()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        using var dataRoot = new TempRoot();   // dossier de données jArvIs : protégé
        using var workRoot = new TempRoot();   // dossier du fichier à isoler : hors des dossiers protégés
        var paths = new JArvIsPaths(dataRoot.Path);
        paths.EnsureCreated(applyPermissions: false);
        var time = new ManualTimeProvider();
        var cooldown = new ActionCooldown(time);

        var store = new QuarantineStore(paths, new QuarantineRepository(temp.Db), new FakeQuarantineKeyStore(), time,
            NullLogger<QuarantineStore>.Instance);
        var checker = new PreconditionChecker(
            new ProtectedTargets(@"C:\Windows", new[] { paths.Root }, ownProcessId: -1),
            new FakeProcessResolver(), cooldown);
        var responder = new Responder(new IActionHandler[] { new QuarantineHandler(store) }, checker,
            new ActionRepository(temp.Db), new SqliteJournal(temp.Db), new FakeModuleSwitch(), cooldown, time,
            NullLogger<Responder>.Instance);

        var file = Path.Combine(workRoot.Path, "eicar.com");
        File.WriteAllText(file, "faux fichier de test");
        var sha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

        var isolated = await responder.ExecuteAsync(
            new ResponseRequest(Guid.NewGuid(), ActionKind.QuarantineFile, file, "test", false), Ct);

        Assert.True(isolated.Success, isolated.Message);
        Assert.True(isolated.Reversible);
        Assert.False(File.Exists(file));

        var undone = await responder.UndoAsync(isolated.ActionId, Ct);

        Assert.True(undone.Success, undone.Message);
        Assert.Equal(sha, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))));
    }
}
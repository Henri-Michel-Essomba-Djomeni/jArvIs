using JArvIs.Core.Config;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Decision.Config;
using JArvIs.Service.Ipc;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class ConfigIpcHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class Rig : IDisposable
    {
        private readonly TempRoot _root = new();

        public Rig()
        {
            Paths = new JArvIsPaths(_root.Path);
            Paths.EnsureCreated(applyPermissions: false);
            Modules = new ModuleSwitch(Paths);
            Autonomy = new AutonomyConfigProvider(Paths, NullLogger<AutonomyConfigProvider>.Instance);
            Journal = new FakeJournal();
            Handler = new ConfigIpcHandler(Modules, Autonomy, Journal, new ManualTimeProvider(),
                NullLogger<ConfigIpcHandler>.Instance);
        }

        public JArvIsPaths Paths { get; }
        public ModuleSwitch Modules { get; }
        public AutonomyConfigProvider Autonomy { get; }
        public FakeJournal Journal { get; }
        public ConfigIpcHandler Handler { get; }

        public void Dispose() => _root.Dispose();
    }

    [Fact]
    public async Task GetModules_ListsTheTwelveModules_AllEnabledByDefault()
    {
        using var rig = new Rig();

        var modules = Assert.IsType<List<ModuleInfo>>(await rig.Handler.HandleAsync("GetModules", default, Ct));

        Assert.Equal(12, modules.Count);
        Assert.Equal("D01", modules[0].Code);
        Assert.Equal("D12", modules[11].Code);
        Assert.All(modules, m => Assert.True(m.Enabled));
    }

    [Fact]
    public async Task SetModule_PersistsTheChange_AndJournalsIt()
    {
        using var rig = new Rig();

        var result = await rig.Handler.HandleAsync("SetModule", TestJson.Parse("{\"code\":\"D02\",\"enabled\":false}"), Ct);

        Assert.True(Assert.IsType<OkResponse>(result).Ok);
        Assert.False(rig.Modules.IsEnabled("D02"));
        Assert.True(rig.Modules.IsEnabled("D01"));
        Assert.False(new ModuleSwitch(rig.Paths).IsEnabled("D02"));   // relu depuis le fichier
        var entry = Assert.Single(rig.Journal.Entries);
        Assert.Equal("Config", entry.Category);
        Assert.Contains("D02", entry.Message);
    }

    [Fact]
    public async Task SetModule_WithAnUnknownCode_IsABadRequest()
    {
        using var rig = new Rig();

        var error = await Assert.ThrowsAsync<IpcException>(() =>
            rig.Handler.HandleAsync("SetModule", TestJson.Parse("{\"code\":\"D99\",\"enabled\":false}"), Ct));

        Assert.Equal("bad_request", error.Code);
        Assert.Empty(rig.Journal.Entries);
    }

    [Fact]
    public async Task SetAutonomy_PersistsValidValues()
    {
        using var rig = new Rig();

        var result = await rig.Handler.HandleAsync("SetAutonomy",
            TestJson.Parse("{\"observeBelow\":30,\"autoActFrom\":60,\"allowAutoActions\":false}"), Ct);

        Assert.True(Assert.IsType<OkResponse>(result).Ok);
        Assert.Equal(new AutonomyConfig(30, 60, false), rig.Autonomy.Get());
        Assert.Single(rig.Journal.Entries);
    }

    [Fact]
    public async Task SetAutonomy_WithInvalidValues_IsABadRequest_AndChangesNothing()
    {
        using var rig = new Rig();

        var error = await Assert.ThrowsAsync<IpcException>(() => rig.Handler.HandleAsync("SetAutonomy",
            TestJson.Parse("{\"observeBelow\":80,\"autoActFrom\":50,\"allowAutoActions\":true}"), Ct));

        Assert.Equal("bad_request", error.Code);
        Assert.Equal(new AutonomyConfig(), rig.Autonomy.Get());
    }

    [Fact]
    public async Task OnlyGetModulesIsOpenToAllUsers()
    {
        using var rig = new Rig();

        Assert.False(rig.Handler.RequiresAdmin("GetModules"));
        Assert.True(rig.Handler.RequiresAdmin("SetModule"));
        Assert.True(rig.Handler.RequiresAdmin("SetAutonomy"));
    }
}
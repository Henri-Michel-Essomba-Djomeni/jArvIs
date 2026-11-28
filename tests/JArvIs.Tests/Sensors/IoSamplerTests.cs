using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Sensors.D06;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class IoSamplerTests
{
    private const ulong OneMb = 1_048_576;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan t) => _now += t;
    }

    private static (IoSampler Sampler, ManualTime Time, Action<Dictionary<int, ulong>> Set) Make(
        Dictionary<int, ulong> initial, int selfPid = 1)
    {
        var time = new ManualTime();
        var current = initial;
        var sampler = new IoSampler(NullLogger<IoSampler>.Instance, time, () => current, selfPid);
        return (sampler, time, next => current = next);
    }

    [Fact]
    public void Le_processus_qui_ecrit_le_plus_est_designe()
    {
        var (s, t, set) = Make(new() { [10] = 0, [20] = 0 });
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(8));
        set(new() { [10] = 2_000_000, [20] = 500_000 });
        Assert.Equal(10, s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Le_plus_gros_ecrivain_gagne()
    {
        var (s, t, set) = Make(new() { [10] = 0, [20] = 0 });
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(4));
        set(new() { [10] = 2_000_000, [20] = 3_000_000 });
        Assert.Equal(20, s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Moins_de_1_Mo_pas_d_attribution()
    {
        var (s, t, set) = Make(new() { [10] = 0 });
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(5));
        set(new() { [10] = 500_000 });
        Assert.Null(s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Le_service_ne_s_accuse_pas_lui_meme()
    {
        var (s, t, set) = Make(new() { [10] = 0, [20] = 0 }, selfPid: 10);
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(5));
        set(new() { [10] = 9_000_000, [20] = 2_000_000 });
        Assert.Equal(20, s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Processus_nouveau_compte_depuis_zero()
    {
        var (s, t, set) = Make(new());
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(3));
        set(new() { [30] = 3_000_000 });
        Assert.Equal(30, s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Releve_trop_ancien_pas_d_attribution()
    {
        var (s, t, set) = Make(new() { [10] = 0 });
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(20));
        set(new() { [10] = 9_000_000 });
        Assert.Null(s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Aucun_releve_pas_d_attribution()
    {
        var (s, _, _) = Make(new() { [10] = 9_000_000 });
        Assert.Null(s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Compteur_qui_diminue_est_ignore()
    {
        var (s, t, set) = Make(new() { [10] = 5_000_000 });
        s.Snapshot();
        t.Advance(TimeSpan.FromSeconds(3));
        set(new() { [10] = 100 });
        Assert.Null(s.TopWriter(Window, OneMb));
    }

    [Fact]
    public void Lecture_reelle_contient_le_processus_courant()
    {
        var counters = IoSampler.ReadAllWriteCounters();
        Assert.NotEmpty(counters);
        Assert.True(counters.ContainsKey(Environment.ProcessId));
    }
}

public class RansomwareAttributionTests
{
    private sealed class ManualTime : TimeProvider
    {
        private readonly DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakePublisher : IEventPublisher
    {
        public List<SecurityEvent> Published { get; } = new();
        public ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct)
        {
            Published.Add(securityEvent);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeIo : IIoSampler
    {
        private readonly Func<int?> _result;
        public FakeIo(Func<int?> result) => _result = result;
        public int? TopWriter(TimeSpan window, ulong minBytes) => _result();
    }

    private static SecurityEvent Mod(int i) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, "D02.File", "FileModified", null,
            $@"C:\jarvis-lab\sous{i % 3}\doc{i:000}.txt", null,
            new Dictionary<string, string> { ["Path"] = $@"C:\jarvis-lab\sous{i % 3}\doc{i:000}.txt" });

    private static async Task<SecurityEvent> Alert(IIoSampler? io)
    {
        var pub = new FakePublisher();
        var d = new RansomwareDetector(NullLogger<RansomwareDetector>.Instance, pub, new ManualTime(), _ => 7.9, io);
        for (int i = 0; i < 30; i++) await d.AnalyzeAsync(Mod(i), CancellationToken.None);
        return Assert.Single(pub.Published);
    }

    [Fact]
    public async Task Alerte_avec_attribution_porte_le_ProcessId()
    {
        var alert = await Alert(new FakeIo(() => 4242));
        Assert.Equal(4242, alert.ProcessId);
        Assert.Equal("io-counters", alert.Data["Attribution"]);
    }

    [Fact]
    public async Task Sans_attribution_pas_de_ProcessId()
    {
        var alert = await Alert(new FakeIo(() => null));
        Assert.Null(alert.ProcessId);
        Assert.False(alert.Data.ContainsKey("Attribution"));
    }

    [Fact]
    public async Task Sans_echantillonneur_l_alerte_part_quand_meme()
    {
        var alert = await Alert(null);
        Assert.Null(alert.ProcessId);
    }

    [Fact]
    public async Task Echantillonneur_en_panne_l_alerte_part_quand_meme()
    {
        var alert = await Alert(new FakeIo(() => throw new InvalidOperationException("panne")));
        Assert.Null(alert.ProcessId);
    }
}

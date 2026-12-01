using JArvIs.Intelligence.Explanation;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

public class LlmClientTests
{
    internal sealed class FakeProvider : ILlmProvider
    {
        private readonly string? _answer;
        private readonly bool _throws;

        public FakeProvider(string source, int order, bool available, string? answer, bool throws = false)
        {
            Source = source;
            Order = order;
            IsAvailable = available;
            _answer = answer;
            _throws = throws;
        }

        public string Source { get; }
        public int Order { get; }
        public bool IsAvailable { get; }
        public int Calls { get; private set; }

        public Task<string?> CompleteAsync(string systemPrompt, string prompt, CancellationToken ct)
        {
            Calls++;
            if (_throws) throw new InvalidOperationException("panne simulée");
            return Task.FromResult(_answer);
        }
    }

    private static LlmClient NewClient(params ILlmProvider[] providers) =>
        new(providers, NullLogger<LlmClient>.Instance);

    [Fact]
    public async Task CompleteAsync_LocalComesFirst_EvenIfRegisteredLast()
    {
        var online = new FakeProvider(LlmSources.Online, 1, true, "réponse en ligne");
        var local = new FakeProvider(LlmSources.Local, 0, true, "réponse locale");

        var result = await NewClient(online, local).CompleteAsync("s", "p", CancellationToken.None);

        Assert.Equal("réponse locale", result!.Text);
        Assert.Equal(LlmSources.Local, result.Source);
        Assert.Equal(0, online.Calls);
    }

    [Fact]
    public async Task CompleteAsync_LocalFails_FallsBackToOnline()
    {
        var local = new FakeProvider(LlmSources.Local, 0, true, null);
        var online = new FakeProvider(LlmSources.Online, 1, true, "réponse en ligne");

        var result = await NewClient(local, online).CompleteAsync("s", "p", CancellationToken.None);

        Assert.Equal(LlmSources.Online, result!.Source);
    }

    [Fact]
    public async Task CompleteAsync_ProviderThrows_NextOneIsTried()
    {
        var local = new FakeProvider(LlmSources.Local, 0, true, null, throws: true);
        var online = new FakeProvider(LlmSources.Online, 1, true, "ok");

        var result = await NewClient(local, online).CompleteAsync("s", "p", CancellationToken.None);

        Assert.Equal("ok", result!.Text);
    }

    [Fact]
    public async Task CompleteAsync_UnavailableProvider_IsSkipped()
    {
        var local = new FakeProvider(LlmSources.Local, 0, false, "ne doit pas être lu");
        var online = new FakeProvider(LlmSources.Online, 1, true, "ok");

        var result = await NewClient(local, online).CompleteAsync("s", "p", CancellationToken.None);

        Assert.Equal("ok", result!.Text);
        Assert.Equal(0, local.Calls);
    }

    [Fact]
    public async Task CompleteAsync_NobodyAnswers_ReturnsNull()
    {
        var client = NewClient(
            new FakeProvider(LlmSources.Local, 0, true, null),
            new FakeProvider(LlmSources.Online, 1, false, "x"));

        Assert.Null(await client.CompleteAsync("s", "p", CancellationToken.None));
    }

    [Fact]
    public void OnlineAvailable_ReflectsOnlineProviderOnly()
    {
        var onlyLocal = NewClient(new FakeProvider(LlmSources.Local, 0, true, "x"));
        var withOnline = NewClient(
            new FakeProvider(LlmSources.Local, 0, true, "x"),
            new FakeProvider(LlmSources.Online, 1, true, "x"));

        Assert.True(onlyLocal.AnyAvailable);
        Assert.False(onlyLocal.OnlineAvailable);
        Assert.True(withOnline.OnlineAvailable);
    }
}

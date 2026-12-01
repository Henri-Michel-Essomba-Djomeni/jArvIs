using System.Net;
using System.Text;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Explanation;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

public sealed class OnlineProviderTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private OnlineProvider CreateProvider(ScriptedHttpHandler handler, string? key = "cle-de-test",
        bool onlineEnabled = true, int timeoutSeconds = 10)
    {
        var paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(paths.Config);
        File.WriteAllText(Path.Combine(paths.Config, "llm.json"), $$"""
            {
              "enabled": true,
              "maxTokens": 400,
              "online": {
                "enabled": {{onlineEnabled.ToString().ToLowerInvariant()}},
                "endpoint": "https://example.test/v1/messages",
                "model": "modele-de-test",
                "timeoutSeconds": {{timeoutSeconds}}
              }
            }
            """);

        var config = new LlmConfigProvider(paths, NullLogger<LlmConfigProvider>.Instance);
        return new OnlineProvider(config, NullLogger<OnlineProvider>.Instance, new HttpClient(handler), () => key);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task CompleteAsync_NormalResponse_ReturnsText_AndSendsKeyAndModel()
    {
        string? seenKey = null;
        var handler = new ScriptedHttpHandler((request, _) =>
        {
            seenKey = request.Headers.TryGetValues("x-api-key", out var values) ? values.First() : null;
            return Task.FromResult(Json(HttpStatusCode.OK, """{"content":[{"type":"text","text":"  Bonjour.  "}]}"""));
        });
        var provider = CreateProvider(handler);

        var text = await provider.CompleteAsync("consigne", "question", CancellationToken.None);

        Assert.Equal("Bonjour.", text);
        Assert.Equal("cle-de-test", seenKey);
        Assert.Contains("modele-de-test", handler.LastBody);
        Assert.Contains("consigne", handler.LastBody);
    }

    [Fact]
    public async Task CompleteAsync_ServerError500_ReturnsNull()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.InternalServerError, "{}")));
        var provider = CreateProvider(handler);

        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_Timeout_ReturnsNull()
    {
        var handler = new ScriptedHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, "{}");
        });
        var provider = CreateProvider(handler, timeoutSeconds: 1);

        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_MalformedJson_ReturnsNull()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "pas du json")));
        var provider = CreateProvider(handler);

        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_CallerCancels_Throws()
    {
        var handler = new ScriptedHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, "{}");
        });
        var provider = CreateProvider(handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.CompleteAsync("s", "q", cts.Token));
    }

    [Fact]
    public async Task NoKey_IsUnavailable_AndNeverCallsTheNetwork()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "{}")));
        var provider = CreateProvider(handler, key: null);

        Assert.False(provider.IsAvailable);
        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task OnlineDisabled_IsUnavailable_AndNeverCallsTheNetwork()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "{}")));
        var provider = CreateProvider(handler, onlineEnabled: false);

        Assert.False(provider.IsAvailable);
        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }
}

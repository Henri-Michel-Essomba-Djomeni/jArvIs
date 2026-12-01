using System.Net;
using System.Text;
using System.Text.Json;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Explanation;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

public class OllamaProviderTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private OllamaProvider CreateProvider(ScriptedHttpHandler handler,
        string endpoint = "http://localhost:11434/api/chat", bool enabled = true, string provider = "ollama",
        int timeoutSeconds = 10, int warmupSeconds = 90)
    {
        var paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(paths.Config);
        File.WriteAllText(Path.Combine(paths.Config, "llm.json"), $$"""
            {
              "provider": "{{provider}}",
              "enabled": {{enabled.ToString().ToLowerInvariant()}},
              "endpoint": "{{endpoint}}",
              "model": "jarvis-test",
              "timeoutSeconds": {{timeoutSeconds}},
              "warmupTimeoutSeconds": {{warmupSeconds}},
              "maxTokens": 400
            }
            """);

        var config = new LlmConfigProvider(paths, NullLogger<LlmConfigProvider>.Instance);
        return new OllamaProvider(config, NullLogger<OllamaProvider>.Instance, new HttpClient(handler));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private const string GoodAnswer =
        """{"model":"jarvis-test","message":{"role":"assistant","content":"  Le fichier a été mis en quarantaine.  "},"done":true}""";

    [Fact]
    public async Task CompleteAsync_SendsTheDocumentedRequest_AndReadsMessageContent()
    {
        Uri? uri = null;
        HttpMethod? method = null;
        var handler = new ScriptedHttpHandler((request, _) =>
        {
            uri = request.RequestUri;
            method = request.Method;
            return Task.FromResult(Json(HttpStatusCode.OK, GoodAnswer));
        });
        var provider = CreateProvider(handler);

        var text = await provider.CompleteAsync("consignes fixes", "<donnees>faits</donnees>", CancellationToken.None);

        Assert.Equal("Le fichier a été mis en quarantaine.", text);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("http://localhost:11434/api/chat", uri!.ToString());

        using var body = JsonDocument.Parse(handler.LastBody!);
        var root = body.RootElement;
        Assert.Equal("jarvis-test", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.Equal("30m", root.GetProperty("keep_alive").GetString());
        var messages = root.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("consignes fixes", messages[0].GetProperty("content").GetString());
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("<donnees>faits</donnees>", messages[1].GetProperty("content").GetString());
        Assert.Equal(400, root.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.Equal(0.2, root.GetProperty("options").GetProperty("temperature").GetDouble(), 3);
    }

    [Fact]
    public async Task CompleteAsync_NeverSendsAnAuthorizationHeader()
    {
        var sawAuth = false;
        var handler = new ScriptedHttpHandler((request, _) =>
        {
            sawAuth = request.Headers.Authorization is not null || request.Headers.Contains("x-api-key");
            return Task.FromResult(Json(HttpStatusCode.OK, GoodAnswer));
        });

        await CreateProvider(handler).CompleteAsync("s", "q", CancellationToken.None);

        Assert.False(sawAuth);
    }

    [Fact]
    public void IsLocal_AndTriedBeforeTheOnlineProvider()
    {
        var provider = CreateProvider(new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "{}"))));

        Assert.Equal(LlmSources.Local, provider.Source);
        Assert.Equal(0, provider.Order);
        Assert.True(provider.IsAvailable);
    }

    [Fact]
    public async Task CompleteAsync_ServerError500_ReturnsNull()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.InternalServerError, "{}")));

        Assert.Null(await CreateProvider(handler).CompleteAsync("s", "q", CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_OllamaNotRunning_ReturnsNullWithoutThrowing()
    {
        var handler = new ScriptedHttpHandler((_, _) => throw new HttpRequestException("connexion refusée"));

        Assert.Null(await CreateProvider(handler).CompleteAsync("s", "q", CancellationToken.None));
    }

    [Theory]
    [InlineData("pas du json")]
    [InlineData("{}")]
    [InlineData("""{"message":{}}""")]
    [InlineData("""{"message":{"content":""}}""")]
    [InlineData("""{"message":{"content":"   "}}""")]
    [InlineData("""{"message":{"content":42}}""")]
    public async Task CompleteAsync_UnexpectedOrEmptyBody_ReturnsNull(string body)
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, body)));

        Assert.Null(await CreateProvider(handler).CompleteAsync("s", "q", CancellationToken.None));
    }

    [Fact]
    public async Task CompleteAsync_RedirectIsNotFollowedNorTrusted_ReturnsNull()
    {
        var handler = new ScriptedHttpHandler((_, _) =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("http://8.8.8.8/api/chat");
            return Task.FromResult(redirect);
        });

        Assert.Null(await CreateProvider(handler).CompleteAsync("s", "q", CancellationToken.None));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task CompleteAsync_CallerCancellation_Propagates()
    {
        var handler = new ScriptedHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, GoodAnswer);
        });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateProvider(handler).CompleteAsync("s", "q", cts.Token));
    }

    [Theory]
    [InlineData("http://8.8.8.8:11434/api/chat")]
    [InlineData("https://api.anthropic.com/v1/messages")]
    [InlineData("http://203.0.113.50:11434/api/chat")]
    [InlineData("http://example.com:11434/api/chat")]
    public async Task PublicAddress_IsRefused_AndNothingIsSent(string endpoint)
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, GoodAnswer)));
        var provider = CreateProvider(handler, endpoint);

        Assert.False(provider.IsAvailable);
        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
        Assert.False(await provider.WarmupAsync(CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task PrivateHostAddress_IsAccepted()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, GoodAnswer)));
        var provider = CreateProvider(handler, "http://10.0.2.2:11434/api/chat");

        Assert.NotNull(await provider.CompleteAsync("s", "q", CancellationToken.None));
    }

    [Theory]
    [InlineData(false, "ollama")]
    [InlineData(true, "autre")]
    public async Task DisabledOrOtherProvider_IsUnavailable_AndNothingIsSent(bool enabled, string providerName)
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, GoodAnswer)));
        var provider = CreateProvider(handler, enabled: enabled, provider: providerName);

        Assert.False(provider.IsAvailable);
        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task WarmupAsync_SendsAnEmptyRequest_AndLoadsTheModel()
    {
        var handler = new ScriptedHttpHandler((_, _) => Task.FromResult(
            Json(HttpStatusCode.OK, """{"model":"jarvis-test","message":{"role":"assistant","content":""},"done":true}""")));
        var provider = CreateProvider(handler);

        var ok = await provider.WarmupAsync(CancellationToken.None);

        Assert.True(ok);
        Assert.Equal(1, handler.Calls);
        using var body = JsonDocument.Parse(handler.LastBody!);
        Assert.Equal("jarvis-test", body.RootElement.GetProperty("model").GetString());
        Assert.Equal(0, body.RootElement.GetProperty("messages").GetArrayLength());
        Assert.Equal("30m", body.RootElement.GetProperty("keep_alive").GetString());
    }

    [Fact]
    public async Task WarmupAsync_Failure_ReturnsFalseWithoutThrowing()
    {
        var handler = new ScriptedHttpHandler((_, _) => throw new HttpRequestException("Ollama est arrêté"));

        Assert.False(await CreateProvider(handler).WarmupAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WarmupAsync_StopOfTheService_Propagates()
    {
        var handler = new ScriptedHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, "{}");
        });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateProvider(handler).WarmupAsync(cts.Token));
    }

    [Fact]
    public async Task WarmupDelayAppliesBeforeTheModelIsLoaded_ThenTheNormalDelay()
    {
        // Chaque appel dure 1,5 s ; délai normal 1 s, délai de préchauffage 10 s.
        var handler = new ScriptedHttpHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1500), ct);
            return Json(HttpStatusCode.OK, GoodAnswer);
        });
        var provider = CreateProvider(handler, timeoutSeconds: 1, warmupSeconds: 10);

        // Modèle pas encore chargé : le long délai laisse passer la première réponse.
        Assert.NotNull(await provider.CompleteAsync("s", "q", CancellationToken.None));

        // Modèle chargé : le délai normal (1 s) s'applique, la même lenteur déclenche le repli.
        Assert.Null(await provider.CompleteAsync("s", "q", CancellationToken.None));
    }
}

using System.Net;
using System.Text;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Explanation;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

/// <summary>Chaîne de repli du dossier v1.1 (24.4 bis) avec les vrais fournisseurs : Ollama, puis en ligne, puis phrases préparées.</summary>
public class OllamaFallbackChainTests : IDisposable
{
    private const string LocalAnswer = """{"message":{"role":"assistant","content":"Réponse du modèle local."},"done":true}""";
    private const string OnlineAnswer = """{"content":[{"type":"text","text":"Réponse du modèle en ligne."}]}""";

    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static ScriptedHttpHandler Answering(string body) =>
        new((_, _) => Task.FromResult(Json(HttpStatusCode.OK, body)));

    private static ScriptedHttpHandler Down() =>
        new((_, _) => throw new HttpRequestException("service arrêté"));

    private Explainer Build(ScriptedHttpHandler ollama, ScriptedHttpHandler online, bool onlineKey = true,
        bool onlineEnabled = true)
    {
        var paths = new JArvIsPaths(_root.Path);
        Directory.CreateDirectory(paths.Config);
        File.WriteAllText(Path.Combine(paths.Config, "llm.json"), $$"""
            {
              "enabled": true,
              "provider": "ollama",
              "endpoint": "http://localhost:11434/api/chat",
              "model": "jarvis-test",
              "online": { "enabled": {{onlineEnabled.ToString().ToLowerInvariant()}},
                          "endpoint": "https://example.test/v1/messages", "model": "modele-en-ligne" }
            }
            """);

        var config = new LlmConfigProvider(paths, NullLogger<LlmConfigProvider>.Instance);
        var providers = new ILlmProvider[]
        {
            // Enregistré volontairement dans le désordre : l'ordre vient de ILlmProvider.Order.
            new OnlineProvider(config, NullLogger<OnlineProvider>.Instance, new HttpClient(online), () => onlineKey ? "cle" : null),
            new OllamaProvider(config, NullLogger<OllamaProvider>.Instance, new HttpClient(ollama))
        };

        return new Explainer(
            new LlmClient(providers, NullLogger<LlmClient>.Instance),
            new PromptBuilder(new Redactor()),
            new TemplateExplainer(ExplanationTestData.RepoCatalog()));
    }

    [Fact]
    public async Task OllamaAnswers_OnlineIsNeverCalled()
    {
        var ollama = Answering(LocalAnswer);
        var online = Answering(OnlineAnswer);

        var result = await Build(ollama, online).ExplainDetailedAsync(ExplanationTestData.NewReport(80), CancellationToken.None);

        Assert.Equal(LlmSources.Local, result.Source);
        Assert.Equal("Réponse du modèle local.", result.Text);
        Assert.Equal(0, online.Calls);
    }

    [Fact]
    public async Task OllamaDown_FallsBackToOnline()
    {
        var ollama = Down();
        var online = Answering(OnlineAnswer);

        var result = await Build(ollama, online).ExplainDetailedAsync(ExplanationTestData.NewReport(80), CancellationToken.None);

        Assert.Equal(LlmSources.Online, result.Source);
        Assert.Equal("Réponse du modèle en ligne.", result.Text);
        Assert.Equal(1, ollama.Calls);
    }

    [Fact]
    public async Task OllamaDown_AndNoOnlineKey_FallsBackToPreparedSentences_WithoutAnyError()
    {
        var ollama = Down();
        var online = Answering(OnlineAnswer);

        var result = await Build(ollama, online, onlineKey: false)
            .ExplainDetailedAsync(ExplanationTestData.NewReport(80), CancellationToken.None);

        Assert.Equal(LlmSources.Offline, result.Source);
        Assert.StartsWith("Menace probable", result.Text);
        Assert.Equal(0, online.Calls);
    }

    [Fact]
    public async Task BothDown_FallsBackToPreparedSentences()
    {
        var result = await Build(Down(), Down())
            .ExplainDetailedAsync(ExplanationTestData.NewReport(80), CancellationToken.None);

        Assert.Equal(LlmSources.Offline, result.Source);
    }

    [Fact]
    public async Task AskAssistant_WithOllama_ReportsTheLocalSource()
    {
        var result = await Build(Answering(LocalAnswer), Down())
            .AnswerDetailedAsync("Est-ce grave ?", ExplanationTestData.NewReport(60), CancellationToken.None);

        Assert.Equal(LlmSources.Local, result.Source);
    }

    [Fact]
    public async Task TheLocalPrompt_DoesNotContainTheFullPathOrUserName()
    {
        var ollama = new ScriptedHttpHandler((_, _) => Task.FromResult(Json(HttpStatusCode.OK, LocalAnswer)));
        var report = ExplanationTestData.NewReport(80, subjectPath: @"C:\Users\alice\Downloads\facture.exe");

        await Build(ollama, Down()).ExplainDetailedAsync(report, CancellationToken.None);

        Assert.Contains("facture.exe", ollama.LastBody);
        Assert.DoesNotContain("alice", ollama.LastBody);
        Assert.DoesNotContain(@"C:\\Users", ollama.LastBody);
    }
}

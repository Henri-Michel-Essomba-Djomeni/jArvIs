using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Fournisseur en ligne (24.4). La clé vient de la variable d'environnement machine JARVIS_LLM_KEY,
/// jamais du code ni de Git. Sans clé, désactivé, erreur ou délai dépassé : null (repli).
/// </summary>
public sealed class OnlineProvider : ILlmProvider
{
    public const string KeyVariable = "JARVIS_LLM_KEY";

    private static readonly HttpClient SharedHttp = new();

    private readonly LlmConfigProvider _config;
    private readonly ILogger<OnlineProvider> _logger;
    private readonly HttpClient _http;
    private readonly Func<string?> _keyReader;

    public OnlineProvider(LlmConfigProvider config, ILogger<OnlineProvider> logger,
        HttpClient? http = null, Func<string?>? keyReader = null)
    {
        _config = config;
        _logger = logger;
        _http = http ?? SharedHttp;
        _keyReader = keyReader ?? ReadKeyFromEnvironment;
    }

    public string Source => LlmSources.Online;

    public int Order => 1;

    public bool IsAvailable
    {
        get
        {
            var config = _config.Get();
            return config.Enabled && config.OnlineOrDefault.Enabled && !string.IsNullOrWhiteSpace(_keyReader());
        }
    }

    public async Task<string?> CompleteAsync(string systemPrompt, string prompt, CancellationToken ct)
    {
        var config = _config.Get();
        var online = config.OnlineOrDefault;
        var key = _keyReader();
        if (!config.Enabled || !online.Enabled || string.IsNullOrWhiteSpace(key)) return null;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, online.TimeoutSeconds)));

        try
        {
            var body = new
            {
                model = online.Model,
                max_tokens = config.MaxTokens,
                system = systemPrompt,
                messages = new[] { new { role = "user", content = prompt } }
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, online.Endpoint)
            {
                Content = JsonContent.Create(body)
            };
            request.Headers.Add("x-api-key", key);
            request.Headers.Add("anthropic-version", "2023-06-01");

            using var response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false),
                cancellationToken: timeout.Token).ConfigureAwait(false);

            var text = json.RootElement.GetProperty("content")[0].GetProperty("text").GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Délai dépassé, erreur HTTP, réponse illisible : repli silencieux. On ne journalise jamais la clé.
            _logger.LogWarning(ex, "D11 : le mode en ligne a échoué, repli sur le mode suivant.");
            return null;
        }
    }

    private static string? ReadKeyFromEnvironment() =>
        Environment.GetEnvironmentVariable(KeyVariable, EnvironmentVariableTarget.Machine)
        ?? Environment.GetEnvironmentVariable(KeyVariable);
}

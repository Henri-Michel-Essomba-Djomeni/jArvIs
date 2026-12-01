using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Fournisseur local Ollama (dossier v1.1, 24.4 bis), par défaut : aucune clé, aucune donnée ne quitte la machine.
/// Essayé avant le fournisseur en ligne. Erreur, délai dépassé, adresse refusée : null (repli sur le suivant).
/// </summary>
public sealed class OllamaProvider : ILlmProvider, ILlmWarmup
{
    private const string KeepAlive = "30m";
    private const double Temperature = 0.2;

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private readonly LlmConfigProvider _config;
    private readonly ILogger<OllamaProvider> _logger;
    private readonly HttpClient _http;
    private readonly object _refusalLock = new();
    private string? _refusedEndpointLogged;
    private volatile bool _modelLoaded;

    public OllamaProvider(LlmConfigProvider config, ILogger<OllamaProvider> logger, HttpClient? http = null)
    {
        _config = config;
        _logger = logger;
        _http = http ?? SharedHttp;
    }

    /// <summary>Client sans délai propre (les délais viennent de la configuration), sans redirection ni proxy.</summary>
    public static HttpClient CreateHttpClient() =>
        new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

    public string Source => LlmSources.Local;

    public int Order => 0;

    public bool IsAvailable
    {
        get
        {
            var config = _config.Get();
            if (!config.Enabled || !string.Equals(config.Provider, "ollama", StringComparison.OrdinalIgnoreCase))
                return false;

            if (LocalAddressGuard.TryCheck(config.Endpoint, out var reason))
                return true;

            LogRefusalOnce(config.Endpoint, reason);
            return false;
        }
    }

    public async Task<string?> CompleteAsync(string systemPrompt, string prompt, CancellationToken ct)
    {
        if (!IsAvailable) return null;

        var config = _config.Get();
        var body = new
        {
            model = config.Model,
            stream = false,
            keep_alive = KeepAlive,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = prompt }
            },
            options = new { num_predict = config.MaxTokens, temperature = Temperature }
        };

        // Tant que le modèle n'est pas chargé, le premier appel peut être long : on applique le délai de préchauffage.
        var seconds = _modelLoaded ? config.TimeoutSeconds : config.WarmupTimeoutSeconds;
        var text = await PostAsync(config.Endpoint, body, seconds, readText: true, ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public async Task<bool> WarmupAsync(CancellationToken ct)
    {
        if (!IsAvailable) return false;

        var config = _config.Get();
        // Requête vide : Ollama charge le modèle en mémoire sans rien générer.
        var body = new
        {
            model = config.Model,
            stream = false,
            keep_alive = KeepAlive,
            messages = Array.Empty<object>()
        };

        var ok = await PostAsync(config.Endpoint, body, config.WarmupTimeoutSeconds, readText: false, ct).ConfigureAwait(false) is not null;
        if (ok)
            _logger.LogInformation("D11 : modèle local {Modele} chargé en mémoire.", config.Model);
        else
            _logger.LogWarning("D11 : préchauffage du modèle local {Modele} impossible, les autres modes prennent le relais.", config.Model);
        return ok;
    }

    /// <summary>Renvoie le texte (ou une chaîne vide si readText est faux) ; null en cas d'échec.</summary>
    private async Task<string?> PostAsync(string endpoint, object body, int timeoutSeconds, bool readText, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds)));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(body) };
            using var response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            _modelLoaded = true;
            if (!readText) return string.Empty;

            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false),
                cancellationToken: timeout.Token).ConfigureAwait(false);

            return json.RootElement.TryGetProperty("message", out var message)
                   && message.TryGetProperty("content", out var content)
                   && content.ValueKind == JsonValueKind.String
                ? content.GetString()
                : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Ollama arrêté, délai dépassé, erreur HTTP, réponse illisible : repli silencieux pour l'utilisateur.
            _logger.LogWarning(ex, "D11 : le modèle local n'a pas répondu, repli sur le mode suivant.");
            return null;
        }
    }

    private void LogRefusalOnce(string endpoint, string reason)
    {
        lock (_refusalLock)
        {
            if (_refusedEndpointLogged == endpoint) return;
            _refusedEndpointLogged = endpoint;
        }

        _logger.LogWarning(
            "D11 : adresse du modèle local refusée ({Raison}). Seuls localhost et les adresses privées sont acceptés.", reason);
    }
}

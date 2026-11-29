using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D09;

/// <summary>Client HTTP pour l'API VirusTotal v3 (fichiers et adresses IP).</summary>
public sealed class VirusTotalClient
{
    private const string FileEndpoint = "https://www.virustotal.com/api/v3/files/";
    private const string IpEndpoint = "https://www.virustotal.com/api/v3/ip_addresses/";
    private const int FileBadThreshold = 5;
    private const int IpBadThreshold = 3;
    private const int MinCleanEngines = 30;
    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LogThrottleInterval = TimeSpan.FromMinutes(10);

    private readonly HttpClient _http;
    private readonly RateLimiter _rateLimiter;
    private readonly ILogger<VirusTotalClient> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly bool _enabled;
    private readonly string? _apiKey;
    private readonly object _logLock = new();
    private DateTimeOffset _lastErrorLogUtc = DateTimeOffset.MinValue;

    public VirusTotalClient(
        HttpClient httpClient,
        RateLimiter rateLimiter,
        ILogger<VirusTotalClient> logger,
        IntelConfig? config = null,
        TimeProvider? timeProvider = null)
        : this(httpClient, rateLimiter, logger, ReadApiKeyFromEnvironment, config?.VirusTotalEnabled ?? true, timeProvider)
    {
    }

    internal VirusTotalClient(
        HttpClient httpClient,
        RateLimiter rateLimiter,
        ILogger<VirusTotalClient> logger,
        Func<string?> apiKeyProvider,
        bool enabled = true,
        TimeProvider? timeProvider = null)
    {
        _http = httpClient;
        _rateLimiter = rateLimiter;
        _logger = logger;
        _enabled = enabled;
        _timeProvider = timeProvider ?? TimeProvider.System;

        var rawKey = apiKeyProvider();
        _apiKey = string.IsNullOrWhiteSpace(rawKey) ? null : rawKey.Trim();
    }

    /// <summary>Indique si une clé API est disponible.</summary>
    public bool HasApiKey => _apiKey is not null;

    /// <summary>Indique si le client est actif (activé par la configuration et doté d'une clé).</summary>
    public bool IsActive => _enabled && HasApiKey;

    /// <summary>Cherche un hash SHA-256 sur VirusTotal. Retourne null si indisponible ou inactif.</summary>
    public Task<IntelResult?> LookupHashAsync(string sha256, CancellationToken ct) =>
        QueryAsync(FileEndpoint + Uri.EscapeDataString(sha256), FileBadThreshold, ct);

    /// <summary>Cherche une adresse IP sur VirusTotal. Retourne null si indisponible ou inactif.</summary>
    public Task<IntelResult?> LookupIpAsync(string ip, CancellationToken ct) =>
        QueryAsync(IpEndpoint + Uri.EscapeDataString(ip), IpBadThreshold, ct);

    private async Task<IntelResult?> QueryAsync(string url, int badThreshold, CancellationToken ct)
    {
        if (!IsActive)
            return null;

        if (!_rateLimiter.TryAcquire())
        {
            LogThrottled("D09 : quota VirusTotal atteint, requête différée ou ignorée.");
            return null;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(DefaultRequestTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("x-apikey", _apiKey);

            using var response = await _http.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new IntelResult(IntelVerdict.Unknown, 0, 0, 0);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                LogThrottled("D09 : VirusTotal signale un dépassement de quota (HTTP 429).");
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                LogThrottled($"D09 : VirusTotal a répondu avec le code HTTP {(int)response.StatusCode}.");
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            return ParseResponse(json, badThreshold);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            LogThrottled("D09 : délai dépassé lors de la requête VirusTotal.");
            return null;
        }
        catch (JsonException)
        {
            LogThrottled("D09 : réponse JSON invalide reçue de VirusTotal.");
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or KeyNotFoundException or InvalidOperationException or FormatException or TimeoutException)
        {
            // Ne jamais exposer le message brut ni les en-têtes susceptibles de contenir la clé API.
            LogThrottled($"D09 : service VirusTotal indisponible ({ex.GetType().Name}).");
            return null;
        }
        catch (Exception ex)
        {
            LogThrottled($"D09 : erreur inattendue du client VirusTotal ({ex.GetType().Name}).");
            return null;
        }
    }

    internal static IntelResult ParseResponse(string json, int badThreshold = FileBadThreshold)
    {
        using var doc = JsonDocument.Parse(json);
        var stats = doc.RootElement
            .GetProperty("data")
            .GetProperty("attributes")
            .GetProperty("last_analysis_stats");

        int malicious = stats.TryGetProperty("malicious", out var m) ? m.GetInt32() : 0;
        int suspicious = stats.TryGetProperty("suspicious", out var s) ? s.GetInt32() : 0;
        int harmless = stats.TryGetProperty("harmless", out var h) ? h.GetInt32() : 0;
        int undetected = stats.TryGetProperty("undetected", out var u) ? u.GetInt32() : 0;
        int cleanVotes = harmless + undetected;
        int total = malicious + suspicious + cleanVotes;

        IntelVerdict verdict;
        if (malicious >= badThreshold)
            verdict = IntelVerdict.Bad;
        else if (malicious >= 1 || suspicious >= 1)
            verdict = IntelVerdict.Suspicious;
        else if (cleanVotes >= MinCleanEngines)
            verdict = IntelVerdict.Clean;
        else
            verdict = IntelVerdict.Unknown;

        return new IntelResult(verdict, malicious, suspicious, total);
    }

    internal static string? ReadApiKeyFromEnvironment()
    {
        var key = Environment.GetEnvironmentVariable("JARVIS_VT_KEY", EnvironmentVariableTarget.Machine);
        if (!string.IsNullOrWhiteSpace(key))
            return key;

        return Environment.GetEnvironmentVariable("JARVIS_VT_KEY", EnvironmentVariableTarget.Process);
    }

    private void LogThrottled(string message)
    {
        var now = _timeProvider.GetUtcNow().ToUniversalTime();
        lock (_logLock)
        {
            if (_lastErrorLogUtc != DateTimeOffset.MinValue && now - _lastErrorLogUtc < LogThrottleInterval)
                return;

            _lastErrorLogUtc = now;
        }

        _logger.LogWarning("{Message}", message);
    }
}

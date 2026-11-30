using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Detection.D01.Hashing;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01;

/// <summary>Gestionnaire IPC pour le message « ScanPath » (analyse d'un fichier à la demande).</summary>
public sealed class ScanIpcHandler : IIpcHandler, IDisposable
{
    public const string MessageTypeName = "ScanPath";
    private const string EventSource = "D01.Scan";
    private const string ScanRequestedKind = "ScanRequested";

    private static readonly string[] Types = [MessageTypeName];
    private static readonly JsonSerializerOptions PayloadJsonOptions = new(IpcJson.Options)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IDetector _detector;
    private readonly FileHashService _hashService;
    private readonly ILogger<ScanIpcHandler> _logger;
    private readonly SemaphoreSlim _semaphore = new(1);

    public ScanIpcHandler(
        FileScanDetector detector,
        FileHashService hashService,
        ILogger<ScanIpcHandler> logger)
        : this((IDetector)detector, hashService, logger)
    {
    }

    internal ScanIpcHandler(
        IDetector detector,
        FileHashService hashService,
        ILogger<ScanIpcHandler> logger)
    {
        _detector = detector;
        _hashService = hashService;
        _logger = logger;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        try
        {
            if (!string.Equals(messageType, MessageTypeName, StringComparison.Ordinal))
            {
                _logger.LogWarning("Message IPC non pris en charge par ScanIpcHandler : {Type}.", messageType);
                return ErrorResponse();
            }

            var fullPath = TryExtractValidPath(payload);
            if (fullPath is null)
                return InvalidPathResponse();

            var securityEvent = new SecurityEvent(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                EventSource,
                ScanRequestedKind,
                ProcessId: null,
                Path: fullPath,
                Sha256: null,
                Data: new Dictionary<string, string> { ["Path"] = fullPath });

            IReadOnlyList<Finding> findings;
            string? sha256;

            await _semaphore.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                findings = await _detector.AnalyzeAsync(securityEvent, ct).ConfigureAwait(false);
                sha256 = await TryGetHashAsync(fullPath, ct).ConfigureAwait(false);
            }
            finally
            {
                _semaphore.Release();
            }

            var verdict = ComputeVerdict(findings);
            var dtoFindings = findings
                .Select(f => new ScanFindingDto(f.RuleId, f.Severity.ToString(), f.Confidence, f.Summary))
                .ToArray();

            return new ScanPathResponse(sha256, verdict, dtoFindings);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors du traitement IPC du message {Type}.", messageType);
            return ErrorResponse();
        }
    }

    private string? TryExtractValidPath(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            return null;

        ScanPathRequest? request;
        try
        {
            request = payload.Deserialize<ScanPathRequest>(PayloadJsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogDebug(ex, "Payload ScanPath invalide.");
            return null;
        }

        var rawPath = request?.Path;
        if (string.IsNullOrWhiteSpace(rawPath) || !Path.IsPathFullyQualified(rawPath))
            return null;

        try
        {
            var fullPath = Path.GetFullPath(rawPath);
            return File.Exists(fullPath) ? fullPath : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<string?> TryGetHashAsync(string fullPath, CancellationToken ct)
    {
        try
        {
            return await _hashService.ComputeHashAsync(fullPath, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de récupérer le hash SHA-256 pour {Chemin}.", fullPath);
            return null;
        }
    }

    internal static string ComputeVerdict(IReadOnlyList<Finding> findings)
    {
        if (findings.Any(f => f.Severity == Severity.Critical && f.Confidence >= 0.9))
            return "malicious";

        if (findings.Any(f => f.Severity >= Severity.Medium))
            return "suspicious";

        if (findings.Any(f => f.RuleId is "D01-TRUST-KNOWN-GOOD-HASH" or "D01-TRUST-MS-SIGNED"))
            return "trusted";

        return "clean";
    }

    private static ScanPathResponse InvalidPathResponse() => new(null, "invalid_path", []);

    private static ScanPathResponse ErrorResponse() => new(null, "error", []);

    public void Dispose() => _semaphore.Dispose();
}

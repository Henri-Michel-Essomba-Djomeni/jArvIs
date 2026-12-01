using System.Security.Cryptography;
using System.Text;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;

namespace JArvIs.Service.Orchestration;

/// <summary>
/// Écrit les preuves d'un incident (11.7) : le rapport complet, l'empreinte du document et les SHA-256
/// des fichiers encore présents sur le disque.
/// </summary>
public sealed class EvidenceWriter
{
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly IIncidentRepository _incidents;
    private readonly JArvIsPaths _paths;
    private readonly TimeProvider _time;
    private readonly ILogger<EvidenceWriter> _logger;

    public EvidenceWriter(IIncidentRepository incidents, JArvIsPaths paths, TimeProvider time,
        ILogger<EvidenceWriter> logger)
    {
        _incidents = incidents;
        _paths = paths;
        _time = time;
        _logger = logger;
    }

    public string DirectoryPath => Path.Combine(_paths.Logs, "evidence");

    public string GetPath(Guid incidentId) => Path.Combine(DirectoryPath, $"{incidentId}.json");

    /// <summary>Écrit le fichier de preuve ; une panne d'écriture ne fait pas échouer la réponse.</summary>
    public async Task WriteAsync(Guid incidentId, CancellationToken ct)
    {
        try
        {
            var report = await _incidents.GetReportAsync(incidentId, ct);
            if (report is null)
            {
                _logger.LogWarning("Preuves de l'incident {IncidentId} impossibles : rapport introuvable", incidentId);
                return;
            }

            var reportJson = StorageJson.Serialize(report);
            var reportHash = Sha256(Encoding.UTF8.GetBytes(reportJson));
            var fileHashes = await HashFilesAsync(report, ct);
            var document = new EvidenceDocument(incidentId, _time.GetUtcNow(), reportHash, fileHashes, report);

            Directory.CreateDirectory(DirectoryPath);
            await File.WriteAllTextAsync(GetPath(incidentId), StorageJson.Serialize(document), Utf8, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Impossible d'écrire les preuves de l'incident {IncidentId}", incidentId);
        }
    }

    private static async Task<IReadOnlyDictionary<string, string>> HashFilesAsync(
        IncidentReport report, CancellationToken ct)
    {
        var candidates = new List<string?>();
        candidates.Add(report.Incident.SubjectPath);
        candidates.AddRange(report.Events.Select(e => e.Path));

        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || hashes.ContainsKey(path) || !File.Exists(path))
                continue;

            try
            {
                await using var stream = File.OpenRead(path);
                hashes[path] = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fichier verrouillé ou supprimé entre-temps : le rapport garde le SHA-256 connu de l'événement.
            }
        }

        return hashes;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

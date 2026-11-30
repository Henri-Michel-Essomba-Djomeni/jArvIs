using System.Security.Cryptography;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JArvIs.Response.Quarantine;

/// <summary>Isolement chiffré et restauration (11.4). Rien ne doit se perdre : en cas d'échec, l'original reprend sa place.</summary>
public sealed class QuarantineStore
{
    public const long DefaultMaxFileBytes = 200L * 1024 * 1024;

    private const string LockedMessage = "fichier verrouillé, un processus l'utilise";

    private readonly JArvIsPaths _paths;
    private readonly IQuarantineRepository _repository;
    private readonly IQuarantineKeyStore _keys;
    private readonly TimeProvider _time;
    private readonly ILogger<QuarantineStore> _logger;
    private readonly long _maxFileBytes;

    public QuarantineStore(JArvIsPaths paths, IQuarantineRepository repository, IQuarantineKeyStore keys,
        TimeProvider time, ILogger<QuarantineStore> logger, long maxFileBytes = DefaultMaxFileBytes)
    {
        _paths = paths;
        _repository = repository;
        _keys = keys;
        _time = time;
        _logger = logger;
        _maxFileBytes = maxFileBytes;
    }

    public async Task<QuarantineResult> IsolateAsync(string path, Guid? incidentId, CancellationToken ct)
    {
        var original = Path.GetFullPath(path);
        var info = new FileInfo(original);
        if (!info.Exists) return QuarantineResult.Failed("fichier introuvable");
        if (info.Length > _maxFileBytes)
            return QuarantineResult.Failed($"fichier trop volumineux (plus de {_maxFileBytes / (1024 * 1024)} Mo)");

        string sha;
        try
        {
            sha = await HashFileAsync(original, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return QuarantineResult.Failed(LockedMessage);
        }

        var id = Guid.NewGuid();
        Directory.CreateDirectory(_paths.Quarantine);
        var raw = Path.Combine(_paths.Quarantine, $"{id}.raw");
        var jqr = Path.Combine(_paths.Quarantine, $"{id}.jqr");

        if (!TryMoveToQuarantine(original, raw))
            return QuarantineResult.Failed(LockedMessage);

        try
        {
            var key = _keys.GetOrCreateKey();
            await EncryptAndVerifyAsync(raw, jqr, key, sha, ct);
            File.Delete(raw);
        }
        catch (Exception ex)
        {
            // Échec de chiffrement ou de contrôle : on supprime le .jqr douteux et on remet l'original en place.
            _logger.LogError(ex, "Échec de la mise en quarantaine de {Path}", original);
            TryDelete(jqr);
            TryPutBack(raw, original);
            if (ex is OperationCanceledException) throw;
            return QuarantineResult.Failed($"échec du chiffrement : {ex.Message}");
        }

        var record = new QuarantineRecord(id, incidentId, original, sha, jqr, _time.GetUtcNow(), null);
        try
        {
            await _repository.AddAsync(record, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Enregistrement en base impossible pour la quarantaine {Id}", id);
            try
            {
                await WriteRestoredFileAsync(jqr, original, sha, ct);
                TryDelete(jqr);
                return QuarantineResult.Failed("échec de l'enregistrement en base : le fichier a été remis en place");
            }
            catch (Exception rollback) when (rollback is not OperationCanceledException)
            {
                _logger.LogError(rollback, "Remise en place impossible pour la quarantaine {Id}", id);
                return QuarantineResult.Failed($"fichier isolé mais non enregistré en base ({id}) : {jqr}");
            }
        }

        return new QuarantineResult(true, $"Fichier mis en quarantaine ({id})", id, sha);
    }

    public async Task<RestoreResult> RestoreAsync(Guid quarantineId, CancellationToken ct)
    {
        var record = await _repository.GetAsync(quarantineId, ct);
        if (record is null) return RestoreResult.Failed("entrée de quarantaine introuvable");
        if (record.RestoredAt is not null) return RestoreResult.Failed("fichier déjà restauré");
        if (!File.Exists(record.StoredPath)) return RestoreResult.Failed("fichier de quarantaine absent");

        try
        {
            var restored = await WriteRestoredFileAsync(record.StoredPath, record.OriginalPath, record.Sha256, ct);
            await _repository.MarkRestoredAsync(quarantineId, _time.GetUtcNow(), ct);
            return new RestoreResult(true, $"Fichier restauré : {restored}", restored, record.Sha256);
        }
        catch (QuarantineCorruptedException ex)
        {
            _logger.LogError(ex, "Fichier de quarantaine {Id} corrompu", quarantineId);
            return RestoreResult.Failed("fichier de quarantaine corrompu");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Restauration impossible pour {Id}", quarantineId);
            return RestoreResult.Failed($"restauration impossible : {ex.Message}");
        }
    }

    // Même volume : simple renommage. Sinon, ou si le renommage échoue : copie puis suppression de l'original.
    private bool TryMoveToQuarantine(string source, string raw)
    {
        try
        {
            File.Move(source, raw);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // On passe à la copie.
        }

        TryDelete(raw);   // une copie partielle d'un déplacement interrompu
        try
        {
            File.Copy(source, raw);
            File.Delete(source);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Fichier verrouillé : l'original reste en place, on annule la copie.
            TryDelete(raw);
            return false;
        }
    }

    private static async Task EncryptAndVerifyAsync(string raw, string jqr, byte[] key, string expectedSha, CancellationToken ct)
    {
        var encrypted = QuarantineCrypto.Encrypt(await File.ReadAllBytesAsync(raw, ct), key);
        await File.WriteAllBytesAsync(jqr, encrypted, ct);

        // Contrôle : le déchiffrement doit redonner exactement le même SHA-256.
        var check = QuarantineCrypto.Decrypt(await File.ReadAllBytesAsync(jqr, ct), key);
        if (!string.Equals(Sha(check), expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("le contrôle du déchiffrement a échoué");
    }

    // Déchiffre vers le chemin d'origine ; s'il est occupé : <nom>.restauré-<aaaammjjhhmmss>.
    private async Task<string> WriteRestoredFileAsync(string jqrPath, string originalPath, string expectedSha, CancellationToken ct)
    {
        var plain = QuarantineCrypto.Decrypt(await File.ReadAllBytesAsync(jqrPath, ct), _keys.GetOrCreateKey());
        if (!string.Equals(Sha(plain), expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new QuarantineCorruptedException("empreinte SHA-256 différente de celle d'origine");

        var directory = Path.GetDirectoryName(originalPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var alternative = $"{originalPath}.restauré-{_time.GetUtcNow():yyyyMMddHHmmss}";
        var target = File.Exists(originalPath) ? alternative : originalPath;
        try
        {
            await WriteNewFileAsync(target, plain, ct);
        }
        catch (IOException) when (target != alternative && File.Exists(originalPath))
        {
            target = alternative;   // le chemin d'origine vient d'être pris entre-temps
            await WriteNewFileAsync(target, plain, ct);
        }
        return target;
    }

    private static async Task WriteNewFileAsync(string path, byte[] content, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await stream.WriteAsync(content, ct);
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }

    private static string Sha(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private void TryPutBack(string raw, string original)
    {
        try
        {
            if (File.Exists(raw)) File.Move(raw, original);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Impossible de remettre {Raw} à {Original} : le fichier reste dans le dossier de quarantaine", raw, original);
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Impossible de supprimer {Path}", path);
        }
    }
}
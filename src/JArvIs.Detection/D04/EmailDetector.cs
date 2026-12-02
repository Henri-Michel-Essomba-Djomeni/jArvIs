using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace JArvIs.Detection.D04;

/// <summary>Détecteur D04 : analyse les e-mails déposés (EmailDropped), envoie les pièces jointes à D01 et les liens à D05.</summary>
public sealed class EmailDetector : IDetector
{
    private const int MaxAttachments = 10;
    private const int MaxLinks = 50;

    private readonly EmlAnalyzer _analyzer;
    private readonly IEventPublisher _publisher;
    private readonly string _tmpRoot;
    private readonly TimeSpan _cleanupDelay;
    private readonly ILogger<EmailDetector> _logger;

    public string Name => "Protection des e-mails";
    public string ModuleCode => "D04";

    /// <param name="tmpRoot">Dossier tmp sous JArvIsPaths.Root, où les pièces jointes sont écrites.</param>
    /// <param name="cleanupDelay">10 minutes par défaut (chapitre 18.2).</param>
    public EmailDetector(
        EmlAnalyzer analyzer, IEventPublisher publisher, string tmpRoot,
        ILogger<EmailDetector> logger, TimeSpan? cleanupDelay = null)
    {
        _analyzer = analyzer;
        _publisher = publisher;
        _tmpRoot = tmpRoot;
        _logger = logger;
        _cleanupDelay = cleanupDelay ?? TimeSpan.FromMinutes(10);
    }

    public bool Handles(SecurityEvent securityEvent) =>
        securityEvent.Kind == "EmailDropped" && !string.IsNullOrWhiteSpace(securityEvent.Path);

    public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        try
        {
            var message = _analyzer.TryLoad(securityEvent.Path!, out var error);
            if (message is null)
            {
                _logger.LogDebug("E-mail {Id} ignoré : {Raison}", securityEvent.Id, error);
                return [];
            }

            var result = _analyzer.Analyze(message, securityEvent.Id);
            await PublishLinksAsync(message, securityEvent, ct).ConfigureAwait(false);
            await PublishAttachmentsAsync(message, securityEvent, ct).ConfigureAwait(false);
            return result.Findings;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Un détecteur ne doit jamais faire tomber le service.
            _logger.LogError(ex, "Erreur inattendue dans le détecteur D04 pour l'événement {Id}.", securityEvent.Id);
            return [];
        }
    }

    private async Task PublishLinksAsync(MimeMessage message, SecurityEvent source, CancellationToken ct)
    {
        foreach (var url in EmlAnalyzer.ExtractUrls(message, MaxLinks))
        {
            await _publisher.PublishAsync(new SecurityEvent(
                Guid.NewGuid(), DateTimeOffset.UtcNow, "D04.Email", "UrlObserved",
                null, null, null,
                new Dictionary<string, string>
                {
                    ["Url"] = url,
                    ["Origin"] = "email",
                    ["EmailEventId"] = source.Id.ToString()
                }), ct).ConfigureAwait(false);
        }
    }

    private async Task PublishAttachmentsAsync(MimeMessage message, SecurityEvent source, CancellationToken ct)
    {
        var folder = Path.Combine(_tmpRoot, Guid.NewGuid().ToString("N"));
        var written = 0;

        foreach (var part in message.Attachments.OfType<MimePart>().Take(MaxAttachments))
        {
            if (part.Content is null) continue;

            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, SafeFileName(part.FileName));
            await using (var stream = File.Create(path))
            {
                await part.Content.DecodeToAsync(stream, ct).ConfigureAwait(false);
            }
            written++;

            await _publisher.PublishAsync(new SecurityEvent(
                Guid.NewGuid(), DateTimeOffset.UtcNow, "D04.Email", "ScanRequested",
                null, path, null,
                new Dictionary<string, string>
                {
                    ["Origin"] = "email",
                    ["EmailEventId"] = source.Id.ToString()
                }), ct).ConfigureAwait(false);
        }

        if (written > 0) ScheduleCleanup(folder);
    }

    private void ScheduleCleanup(string folder)
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(_cleanupDelay).ConfigureAwait(false);
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Nettoyage de {Dossier} impossible pour l'instant.", folder);
            }
        });
    }

    private static string SafeFileName(string? name)
    {
        var clean = Path.GetFileName(name ?? "");
        if (string.IsNullOrWhiteSpace(clean)) clean = "piece-jointe";
        foreach (var c in Path.GetInvalidFileNameChars()) clean = clean.Replace(c, '_');
        return clean.Length > 100 ? clean[..100] : clean;
    }
}
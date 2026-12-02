using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D05;

/// <summary>Détecteur D05 : juge les adresses de UrlObserved et d'où vient un fichier (FileDownloaded).</summary>
public sealed class UrlDetector : IDetector
{
    private readonly UrlAnalyzer _analyzer;
    private readonly ILogger<UrlDetector> _logger;

    public string Name => "Protection web";
    public string ModuleCode => "D05";

    public UrlDetector(UrlAnalyzer analyzer, ILogger<UrlDetector> logger)
    {
        _analyzer = analyzer;
        _logger = logger;
    }

    public bool Handles(SecurityEvent securityEvent)
    {
        if (securityEvent.Data is null) return false;
        return securityEvent.Kind switch
        {
            "UrlObserved" => securityEvent.Data.ContainsKey("Url"),
            "FileDownloaded" => securityEvent.Data.ContainsKey("HostUrl") || securityEvent.Data.ContainsKey("ReferrerUrl"),
            _ => false
        };
    }

    public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        try
        {
            var findings = new List<Finding>();
            var seenRules = new HashSet<string>();

            foreach (var url in UrlsOf(securityEvent))
            {
                foreach (var finding in _analyzer.Analyze(url, securityEvent.Id).Findings)
                {
                    if (seenRules.Add(finding.RuleId)) findings.Add(finding);
                }
            }
            return Task.FromResult<IReadOnlyList<Finding>>(findings);
        }
        catch (Exception ex)
        {
            // Un détecteur ne doit jamais faire tomber le service.
            _logger.LogError(ex, "Erreur inattendue dans le détecteur D05 pour l'événement {Id}.", securityEvent.Id);
            return Task.FromResult<IReadOnlyList<Finding>>([]);
        }
    }

    private static IEnumerable<string> UrlsOf(SecurityEvent securityEvent)
    {
        var data = securityEvent.Data;
        if (securityEvent.Kind == "UrlObserved")
        {
            if (data.TryGetValue("Url", out var url)) yield return url;
            yield break;
        }

        // FileDownloaded : d'où vient le fichier, et par quelle page.
        if (data.TryGetValue("HostUrl", out var host)) yield return host;
        if (data.TryGetValue("ReferrerUrl", out var referrer)) yield return referrer;
    }
}
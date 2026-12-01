using System.Net;
using JArvIs.Core.Models;

namespace JArvIs.Detection.D05;

/// <summary>Verdict (Dangereux, Suspect, Rien d'anormal, Non analysable) et findings d'une adresse web.</summary>
public sealed record UrlAnalysis(string Verdict, IReadOnlyList<Finding> Findings, string? Error = null);

/// <summary>Juge une adresse web avec les règles du chapitre 19.3. Ne lève jamais d'exception.</summary>
public sealed class UrlAnalyzer
{
    private static readonly string[] Shorteners = { "bit.ly", "tinyurl.com", "t.co", "goo.gl", "ow.ly", "is.gd", "cutt.ly" };
    private static readonly string[] LoginKeywords = { "login", "verify", "secure", "update", "account", "password" };
    private static readonly HashSet<string> SuspiciousTlds = new(StringComparer.OrdinalIgnoreCase)
        { "zip", "mov", "top", "xyz", "click", "gq", "tk", "work", "country" };

    private readonly DomainLists _lists;

    public UrlAnalyzer(DomainLists lists) => _lists = lists;

    public UrlAnalysis Analyze(string? url, Guid eventId = default)
    {
        try
        {
            return AnalyzeCore(url, eventId);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new UrlAnalysis("Non analysable", Array.Empty<Finding>(), "Adresse illisible.");
        }
    }

    private UrlAnalysis AnalyzeCore(string? url, Guid eventId)
    {
        if (string.IsNullOrWhiteSpace(url) ||
    !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
    string.IsNullOrEmpty(uri.Host))
        {
            return new UrlAnalysis("Non analysable", Array.Empty<Finding>(), "Adresse invalide ou non web (http ou https attendu).");
        }

        var findings = new List<Finding>();
        void Add(string rule, Severity severity, double confidence, string summary) =>
            findings.Add(new Finding(Guid.NewGuid(), eventId, rule, severity, confidence, summary));

        // IdnHost : toujours en minuscules et en ASCII (les caractères non latins deviennent xn--).
        var host = uri.IdnHost.Trim('[', ']').ToLowerInvariant();
        var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var isIp = IPAddress.TryParse(host, out _);
        var registrable = isIp ? host : DomainTools.RegistrableDomain(host, _lists.TwoLevelSuffixes);
        var isBrand = _lists.Brands.Contains(registrable);

        // D05-BAD-DOMAIN : le domaine ou l'un de ses parents est dans bad-domains.txt
        if (!isIp)
        {
            for (var i = 0; i <= labels.Length - 2; i++)
            {
                var candidate = string.Join('.', labels[i..]);
                if (_lists.BadDomains.Contains(candidate))
                {
                    Add("D05-BAD-DOMAIN", Severity.Critical, 1.0, $"Le domaine {candidate} figure dans la liste des domaines dangereux.");
                    break;
                }
            }
        }

        // D05-LOOKALIKE et D05-BRAND-IN-HOST (inutiles si le domaine est lui-même une marque)
        if (!isIp && !isBrand)
        {
            var registrableLabelCount = registrable.Split('.').Length;
            var nameLabels = labels[..^(registrableLabelCount - 1)];
            var candidates = nameLabels
                .SelectMany(l => l.Split('-', StringSplitOptions.RemoveEmptyEntries).Append(l))
                .Distinct()
                .ToList();

            string? lookalike = null;
            string? brandInHost = null;
            foreach (var candidate in candidates)
            {
                foreach (var (name, _) in _lists.BrandEntries)
                {
                    if (candidate == name)
                    {
                        brandInHost ??= name;
                        continue;
                    }

                    // On ignore les libellés de moins de 5 caractères (faux positifs).
                    if (candidate.Length >= 5 && Math.Abs(candidate.Length - name.Length) <= 2)
                    {
                        var distance = DomainTools.Levenshtein(candidate, name);
                        if (distance is 1 or 2) lookalike ??= $"« {candidate} » ressemble à la marque « {name} »";
                    }
                }
            }

            if (lookalike is not null)
                Add("D05-LOOKALIKE", Severity.High, 0.8, $"Domaine qui imite une marque : {lookalike}.");
            if (brandInHost is not null)
                Add("D05-BRAND-IN-HOST", Severity.High, 0.7, $"Le nom de la marque « {brandInHost} » apparaît dans {host}, qui n'est pas son site.");
        }

        if (isIp)
            Add("D05-HOST-IP", Severity.Medium, 0.6, $"L'adresse utilise une adresse IP ({host}) au lieu d'un nom de domaine.");

        if (labels.Any(l => l.StartsWith("xn--", StringComparison.Ordinal)))
            Add("D05-PUNYCODE", Severity.Medium, 0.6, $"Le domaine {host} utilise des caractères déguisés (punycode).");

        if (uri.Scheme == Uri.UriSchemeHttp && host != "localhost")
            Add("D05-NO-HTTPS", Severity.Low, 0.3, "La connexion n'est pas chiffrée (http).");

        if (labels.Length >= 5)
            Add("D05-MANY-SUBDOMAINS", Severity.Low, 0.3, $"L'hôte {host} contient {labels.Length} niveaux.");

        if (Shorteners.Any(s => host == s || host.EndsWith("." + s, StringComparison.Ordinal)))
            Add("D05-SHORTENER", Severity.Low, 0.3, $"Raccourcisseur d'adresse ({host}) : la destination est cachée.");

        if (labels.Length >= 2 && SuspiciousTlds.Contains(labels[^1]))
            Add("D05-SUSPICIOUS-TLD", Severity.Low, 0.3, $"Extension de domaine fréquemment abusée (.{labels[^1]}).");

        var path = uri.AbsolutePath.ToLowerInvariant();
        if (!isBrand && LoginKeywords.Any(path.Contains))
            Add("D05-LOGIN-KEYWORDS", Severity.Low, 0.3, "Le chemin évoque une connexion ou une vérification de compte.");

        return new UrlAnalysis(VerdictOf(findings), findings);
    }

    private static string VerdictOf(IReadOnlyList<Finding> findings)
    {
        if (findings.Any(f => f.Severity >= Severity.High && f.Confidence >= 0.7)) return "Dangereux";
        if (findings.Any(f => f.Severity >= Severity.Medium)) return "Suspect";
        return "Rien d'anormal";
    }
}
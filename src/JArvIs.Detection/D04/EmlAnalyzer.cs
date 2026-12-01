using System.Net;
using System.Text.RegularExpressions;
using JArvIs.Core.Models;
using MimeKit;

namespace JArvIs.Detection.D04;

/// <summary>Résultat d'une analyse : verdict (Dangereux, Suspect, Rien d'anormal, Non analysable) et findings.</summary>
public sealed record EmlAnalysis(string Verdict, IReadOnlyList<Finding> Findings, string? Error = null);

/// <summary>Analyse un message .eml avec les règles du chapitre 18.3. Aucune exception ne sort d'AnalyzeFile.</summary>
public sealed class EmlAnalyzer
{
	public const long MaxBytes = 25L * 1024 * 1024;
	private const int MaxHtmlChars = 1_000_000;
	private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

	private static readonly string[] DangerousExtensions =
		{ ".exe", ".scr", ".js", ".jse", ".vbs", ".vbe", ".wsf", ".hta", ".lnk", ".iso", ".img", ".bat", ".cmd", ".ps1", ".jar", ".msi" };
	private static readonly string[] MacroExtensions = { ".docm", ".xlsm", ".pptm" };
	private static readonly string[] DocumentExtensions =
		{ ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".jpg", ".jpeg", ".png", ".rtf" };
	private static readonly string[] Shorteners = { "bit.ly", "tinyurl.com", "t.co", "goo.gl", "ow.ly", "is.gd", "cutt.ly" };

	private static readonly string[] DefaultUrgencyWords =
	{
		"urgent", "immédiatement", "compte suspendu", "vérifiez", "mot de passe", "action requise",
		"verify", "suspended", "password"
	};

	private static readonly Regex LinkRegex = new(
		"<a\\s+[^>]*href\\s*=\\s*[\"']([^\"']+)[\"'][^>]*>(.*?)</a>",
		RegexOptions.IgnoreCase | RegexOptions.Singleline, RegexTimeout);

	private static readonly Regex TagRegex = new("<[^>]+>", RegexOptions.Singleline, RegexTimeout);

	private static readonly Regex EmailInText = new(
		"[A-Za-z0-9._%+-]+@([A-Za-z0-9-]+(?:\\.[A-Za-z0-9-]+)+)", RegexOptions.None, RegexTimeout);

	private readonly string[] _urgencyWords;

	/// <param name="urgencyWords">Contenu de rules/intel/urgency-words.txt. Liste intégrée si absent.</param>
	public EmlAnalyzer(IEnumerable<string>? urgencyWords = null)
	{
		_urgencyWords = (urgencyWords ?? DefaultUrgencyWords)
			.Select(w => w.Trim().ToLowerInvariant())
			.Where(w => w.Length > 0)
			.ToArray();
	}

	/// <summary>Charge un .eml. Renvoie null avec la raison dans <paramref name="error"/> si c'est impossible.</summary>
	public MimeMessage? TryLoad(string path, out string? error)
	{
		error = null;
		try
		{
			if (!string.Equals(Path.GetExtension(path), ".eml", StringComparison.OrdinalIgnoreCase))
			{
				error = "Ce fichier n'est pas un message .eml.";
				return null;
			}

			var info = new FileInfo(path);
			if (!info.Exists) { error = "Fichier introuvable."; return null; }
			if (info.Length > MaxBytes) { error = "Fichier trop volumineux (25 Mo maximum)."; return null; }

			return MimeMessage.Load(path);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			error = "Message illisible ou corrompu.";
			return null;
		}
	}

	public EmlAnalysis AnalyzeFile(string path, Guid eventId = default)
	{
		var message = TryLoad(path, out var error);
		if (message is null) return NotAnalyzable(error ?? "Message illisible ou corrompu.");

		try { return Analyze(message, eventId); }
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return NotAnalyzable("Message illisible ou corrompu.");
		}
	}

	/// <summary>Les adresses web (http et https) des liens HTML, sans doublon, pour D05.</summary>
	public static IReadOnlyList<string> ExtractUrls(MimeMessage message, int max = 50)
	{
		var urls = new List<string>();
		var html = Truncate(message.HtmlBody, MaxHtmlChars);
		if (string.IsNullOrEmpty(html)) return urls;

		try
		{
			foreach (Match match in LinkRegex.Matches(html))
			{
				if (Uri.TryCreate(match.Groups[1].Value.Trim(), UriKind.Absolute, out var uri) &&
					(uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
					!urls.Contains(uri.AbsoluteUri))
				{
					urls.Add(uri.AbsoluteUri);
					if (urls.Count >= max) break;
				}
			}
		}
		catch (RegexMatchTimeoutException)
		{
			// contenu pathologique : on garde ce qui a été trouvé
		}
		return urls;
	}

	public EmlAnalysis Analyze(MimeMessage message, Guid eventId = default)
	{
		var findings = new List<Finding>();
		void Add(string rule, Severity severity, double confidence, string summary) =>
			findings.Add(new Finding(Guid.NewGuid(), eventId, rule, severity, confidence, summary));

		var fromMailbox = message.From.Mailboxes.FirstOrDefault();
		var fromDomain = fromMailbox?.Domain?.ToLowerInvariant();

		// ---- En-têtes ----
		foreach (var header in message.Headers.Where(h =>
					 string.Equals(h.Field, "Authentication-Results", StringComparison.OrdinalIgnoreCase)))
		{
			var value = header.Value.ToLowerInvariant();
			if (value.Contains("spf=fail") || value.Contains("dkim=fail") || value.Contains("dmarc=fail"))
			{
				Add("D04-AUTH-FAIL", Severity.High, 0.7, "L'authentification de l'expéditeur a échoué (SPF, DKIM ou DMARC).");
				break;
			}
		}

		var replyDomain = message.ReplyTo.Mailboxes.FirstOrDefault()?.Domain?.ToLowerInvariant();
		if (fromDomain is not null && replyDomain is not null && replyDomain != fromDomain)
			Add("D04-SPOOF-REPLYTO", Severity.Medium, 0.6, $"Les réponses iraient vers {replyDomain}, pas vers {fromDomain}.");

		var returnPathDomain = DomainOfHeader(message.Headers["Return-Path"]);
		if (fromDomain is not null && returnPathDomain is not null && returnPathDomain != fromDomain)
			Add("D04-SPOOF-RETURNPATH", Severity.Low, 0.4, $"Le chemin de retour ({returnPathDomain}) diffère de l'expéditeur ({fromDomain}).");

		if (fromMailbox is not null && fromDomain is not null && !string.IsNullOrWhiteSpace(fromMailbox.Name))
		{
			var shownDomain = FirstEmailDomain(fromMailbox.Name);
			if (shownDomain is not null && shownDomain != fromDomain)
				Add("D04-DISPLAY-NAME", Severity.Medium, 0.6, $"Le nom affiché contient une adresse en {shownDomain}, l'expéditeur réel est en {fromDomain}.");
		}

		// ---- Liens ----
		var html = Truncate(message.HtmlBody, MaxHtmlChars);
		var linksTimedOut = false;
		if (!string.IsNullOrEmpty(html))
			AnalyzeLinks(html, Add, ref linksTimedOut);

		// ---- Pièces jointes ----
		foreach (var attachment in message.Attachments)
		{
			var name = attachment.ContentDisposition?.FileName ?? attachment.ContentType?.Name;
			if (string.IsNullOrWhiteSpace(name)) continue;
			AnalyzeAttachmentName(name, Add);
		}

		// ---- Urgence ----
		var text = message.TextBody;
		if (string.IsNullOrEmpty(text) && !linksTimedOut) text = StripTags(html);
		var haystack = ((message.Subject ?? "") + " " + (text ?? "")).ToLowerInvariant();
		if (_urgencyWords.Count(w => haystack.Contains(w)) >= 2)
			Add("D04-URGENCY", Severity.Low, 0.3, "Le message utilise un ton d'urgence ou de menace.");

		return new EmlAnalysis(VerdictOf(findings), findings);
	}

	private static void AnalyzeLinks(string html, Action<string, Severity, double, string> add, ref bool timedOut)
	{
		var reported = new HashSet<string>();
		try
		{
			foreach (Match match in LinkRegex.Matches(html))
			{
				var href = match.Groups[1].Value.Trim();
				var visible = StripTags(match.Groups[2].Value).Trim();
				if (!Uri.TryCreate(href, UriKind.Absolute, out var target) ||
					(target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps))
					continue;

				var host = target.Host.ToLowerInvariant();

				var visibleHost = HostOfVisibleText(visible);
				if (visibleHost is not null && NormalizeHost(visibleHost) != NormalizeHost(host) && reported.Add("M" + host))
					add("D04-LINK-MISMATCH", Severity.High, 0.8, $"Le lien affiche {visibleHost} mais mène à {host}.");

				if (IPAddress.TryParse(host.Trim('[', ']'), out _) && reported.Add("I" + host))
					add("D04-LINK-IP", Severity.Medium, 0.6, $"Un lien pointe vers une adresse IP ({host}).");

				if (host.Split('.').Any(l => l.StartsWith("xn--", StringComparison.Ordinal)) && reported.Add("P" + host))
					add("D04-LINK-PUNYCODE", Severity.Medium, 0.6, $"Le lien {host} utilise des caractères déguisés (punycode).");

				if (Shorteners.Any(s => host == s || host.EndsWith("." + s, StringComparison.Ordinal)) && reported.Add("S" + host))
					add("D04-LINK-SHORTENER", Severity.Low, 0.3, $"Le lien passe par un raccourcisseur ({host}).");
			}
		}
		catch (RegexMatchTimeoutException)
		{
			timedOut = true; // contenu pathologique : on s'arrête, sans bloquer le service
		}
	}

	private static void AnalyzeAttachmentName(string name, Action<string, Severity, double, string> add)
	{
		var extension = Path.GetExtension(name).ToLowerInvariant();
		var stem = Path.GetFileNameWithoutExtension(name);
		var innerExtension = Path.GetExtension(stem).ToLowerInvariant();

		if (DangerousExtensions.Contains(extension) && DocumentExtensions.Contains(innerExtension))
			add("D04-ATTACH-DOUBLE-EXT", Severity.High, 0.9, $"La pièce jointe « {name} » se fait passer pour un document mais s'exécute.");

		if (DangerousExtensions.Contains(extension))
			add("D04-ATTACH-DANGEROUS", Severity.High, 0.8, $"La pièce jointe « {name} » est d'un type exécutable ou dangereux.");

		if (MacroExtensions.Contains(extension))
			add("D04-ATTACH-MACRO", Severity.Medium, 0.5, $"La pièce jointe « {name} » peut contenir des macros.");
	}

	private static string VerdictOf(IReadOnlyList<Finding> findings)
	{
		if (findings.Any(f => f.Severity >= Severity.High && f.Confidence >= 0.7)) return "Dangereux";
		if (findings.Any(f => f.Severity >= Severity.Medium)) return "Suspect";
		return "Rien d'anormal";
	}

	private static EmlAnalysis NotAnalyzable(string reason) =>
		new("Non analysable", Array.Empty<Finding>(), reason);

	// ---- Petits utilitaires ----

	private static string? Truncate(string? text, int max) =>
		text is null ? null : text.Length <= max ? text : text[..max];

	private static string StripTags(string? html)
	{
		if (string.IsNullOrEmpty(html)) return "";
		try { return TagRegex.Replace(html, " "); }
		catch (RegexMatchTimeoutException) { return ""; }
	}

	private static string NormalizeHost(string host) =>
		host.ToLowerInvariant().StartsWith("www.", StringComparison.Ordinal) ? host[4..].ToLowerInvariant() : host.ToLowerInvariant();

	/// <summary>Si le texte visible d'un lien ressemble à une adresse web, renvoie son hôte.</summary>
	private static string? HostOfVisibleText(string visible)
	{
		if (string.IsNullOrWhiteSpace(visible) || visible.Contains(' ')) return null;
		var candidate = visible.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? visible : "http://" + visible;
		if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return null;
		// Un mot isolé sans point (« Cliquez ») n'est pas une adresse web.
		return uri.Host.Contains('.') ? uri.Host.ToLowerInvariant() : null;
	}

	private static string? DomainOfHeader(string? value)
	{
		if (string.IsNullOrWhiteSpace(value)) return null;
		var at = value.LastIndexOf('@');
		if (at < 0) return null;
		return value[(at + 1)..].Trim('<', '>', ' ', '\r', '\n').ToLowerInvariant();
	}

	private static string? FirstEmailDomain(string text)
	{
		try
		{
			var match = EmailInText.Match(text);
			return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
		}
		catch (RegexMatchTimeoutException) { return null; }
	}
}
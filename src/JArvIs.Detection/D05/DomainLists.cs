namespace JArvIs.Detection.D05;

/// <summary>Les listes de rules/intel/ : marques, domaines dangereux, suffixes à deux niveaux.</summary>
public sealed class DomainLists
{
    private static readonly string[] DefaultBrands =
    {
        "google.com", "microsoft.com", "apple.com", "paypal.com", "facebook.com", "instagram.com",
        "whatsapp.com", "amazon.com", "netflix.com", "orange.cm", "mtn.cm"
    };
    private static readonly string[] DefaultBadDomains =
        { "malware-demo.example", "free-prizes.example", "evil-download.example" };
    private static readonly string[] DefaultSuffixes = { "co.uk", "com.au", "co.za", "com.cm", "co.cm" };

    public IReadOnlySet<string> Brands { get; }
    public IReadOnlySet<string> BadDomains { get; }
    public IReadOnlySet<string> TwoLevelSuffixes { get; }

    /// <summary>Chaque marque avec son nom (premier libellé : « microsoft ») et son domaine (« microsoft.com »).</summary>
    public IReadOnlyList<(string Name, string Domain)> BrandEntries { get; }

    /// <param name="brands">null : liste par défaut du dossier.</param>
    public DomainLists(
        IEnumerable<string>? brands = null,
        IEnumerable<string>? badDomains = null,
        IEnumerable<string>? twoLevelSuffixes = null)
    {
        Brands = Clean(brands ?? DefaultBrands);
        BadDomains = Clean(badDomains ?? DefaultBadDomains);
        TwoLevelSuffixes = Clean(twoLevelSuffixes ?? DefaultSuffixes);
        BrandEntries = Brands.Select(d => (Name: d.Split('.')[0], Domain: d)).ToList();
    }

    /// <summary>Charge les trois fichiers du dossier ; un fichier absent est remplacé par la liste par défaut.</summary>
    public static DomainLists Load(string? folder)
    {
        static IEnumerable<string>? Read(string? folder, string name)
        {
            if (folder is null) return null;
            var path = Path.Combine(folder, name);
            return File.Exists(path) ? File.ReadAllLines(path) : null;
        }

        return new DomainLists(
            Read(folder, "brands.txt"),
            Read(folder, "bad-domains.txt"),
            Read(folder, "two-level-suffixes.txt"));
    }

    /// <summary>Remonte depuis le dossier de l'application jusqu'à un dossier rules/intel.</summary>
    public static string? FindIntelFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "rules", "intel");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }

    private static HashSet<string> Clean(IEnumerable<string> lines) =>
        new(lines.Select(l => l.Trim().ToLowerInvariant())
                 .Where(l => l.Length > 0 && !l.StartsWith('#')),
            StringComparer.OrdinalIgnoreCase);
}
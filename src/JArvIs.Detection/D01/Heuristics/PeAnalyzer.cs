using System.Buffers;
using System.Reflection.PortableExecutable;
using System.Text;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Heuristics;

/// <summary>Analyse heuristique des fichiers PE (étape 7a du détecteur D01).</summary>
public sealed class PeAnalyzer
{
    private const int MinSectionSizeForEntropy = 4096; // 4 Ko
    private const double HighEntropyThreshold = 7.2;
    private const int MinSuspiciousApiCount = 3;
    private const long MaxApiScanBytes = 20L * 1024 * 1024; // 20 Mo

    private static readonly string[] PackerSectionNames =
        ["UPX0", "UPX1", ".aspack", ".themida", ".vmp0"];

    private static readonly byte[][] SuspiciousApiPatterns =
    [
        Encoding.ASCII.GetBytes("VirtualAllocEx"),
        Encoding.ASCII.GetBytes("WriteProcessMemory"),
        Encoding.ASCII.GetBytes("CreateRemoteThread"),
        Encoding.ASCII.GetBytes("SetWindowsHookEx"),
        Encoding.ASCII.GetBytes("URLDownloadToFile"),
        Encoding.ASCII.GetBytes("IsDebuggerPresent"),
    ];

    private readonly ILogger<PeAnalyzer> _logger;

    public PeAnalyzer(ILogger<PeAnalyzer> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Analyse un fichier PE et retourne les findings heuristiques (entropie, packer, API suspectes).
    /// Retourne une liste vide si le fichier n'est pas un PE ou en cas d'erreur.
    /// </summary>
    public IReadOnlyList<Finding> Analyze(string filePath, Guid eventId)
    {
        TryAnalyze(filePath, eventId, out var findings);
        return findings;
    }

    /// <summary>
    /// Tente d'ouvrir le fichier comme un PE valide (commence par "MZ" et lisible par <see cref="PEReader"/>).
    /// Retourne <c>false</c> avec une liste vide si ce n'est pas un PE ou en cas d'erreur.
    /// </summary>
    public bool TryAnalyze(string filePath, Guid eventId, out IReadOnlyList<Finding> findings)
    {
        findings = [];
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 65536);

            // Vérifier l'en-tête MZ
            Span<byte> header = stackalloc byte[2];
            if (stream.ReadAtLeast(header, 2, throwOnEndOfStream: false) < 2)
                return false;

            if (header[0] != (byte)'M' || header[1] != (byte)'Z')
                return false;

            stream.Position = 0;

            using var peReader = new PEReader(stream, PEStreamOptions.LeaveOpen);
            var peHeaders = peReader.PEHeaders;
            if (peHeaders.PEHeader is null)
                return false;

            // Collecter les informations de section
            var sectionInfos = CollectSectionInfos(stream, peHeaders);

            // Analyser les sections pour entropie et packer
            var results = AnalyzeSections(sectionInfos, eventId);

            // Analyser les API suspectes dans les 20 premiers Mo
            stream.Position = 0;
            var apiCount = (int)Math.Min(stream.Length, MaxApiScanBytes);
            if (apiCount > 0)
            {
                var buffer = ArrayPool<byte>.Shared.Rent(apiCount);
                try
                {
                    var bytesRead = stream.ReadAtLeast(buffer.AsSpan(0, apiCount), apiCount, throwOnEndOfStream: false);
                    var apiFinding = AnalyzeSuspiciousApis(buffer.AsSpan(0, bytesRead), eventId);
                    if (apiFinding is not null)
                        results.Add(apiFinding);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            findings = results;
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Impossible d'analyser le PE : {Chemin}.", filePath);
            return false;
        }
    }

    /// <summary>Vérifie si un fichier commence par l'en-tête MZ.</summary>
    public static bool StartsWithMz(string filePath)
    {
        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096);

            Span<byte> header = stackalloc byte[2];
            if (stream.ReadAtLeast(header, 2, throwOnEndOfStream: false) < 2)
                return false;

            return header[0] == (byte)'M' && header[1] == (byte)'Z';
        }
        catch
        {
            return false;
        }
    }

    private static List<SectionInfo> CollectSectionInfos(FileStream stream, PEHeaders peHeaders)
    {
        var sections = new List<SectionInfo>(peHeaders.SectionHeaders.Length);
        foreach (var sectionHeader in peHeaders.SectionHeaders)
        {
            var offset = sectionHeader.PointerToRawData;
            var size = sectionHeader.SizeOfRawData;

            // Vérifier les bornes du fichier (en long pour éviter tout dépassement)
            if (offset < 0 || size <= 0 || (long)offset + size > stream.Length)
                continue;

            var buffer = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                stream.Position = offset;
                var read = stream.ReadAtLeast(buffer.AsSpan(0, size), size, throwOnEndOfStream: false);
                if (read < size)
                    continue;

                var entropy = Entropy(buffer.AsSpan(0, size));
                sections.Add(new SectionInfo(sectionHeader.Name.TrimEnd('\0'), size, entropy));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        return sections;
    }

    /// <summary>
    /// Analyse les sections collectées pour détecter une entropie élevée et des noms de packer.
    /// Visible pour les tests unitaires.
    /// </summary>
    internal static List<Finding> AnalyzeSections(IReadOnlyList<SectionInfo> sections, Guid eventId)
    {
        var findings = new List<Finding>();
        var highEntropyReported = false;
        var packerReported = false;

        foreach (var section in sections)
        {
            var cleanName = section.Name.TrimEnd('\0');

            // D01-HEUR-HIGH-ENTROPY : section ≥ 4 Ko et entropie > 7,2
            if (!highEntropyReported &&
                section.Size >= MinSectionSizeForEntropy &&
                section.Entropy > HighEntropyThreshold)
            {
                findings.Add(new Finding(
                    Guid.NewGuid(),
                    eventId,
                    "D01-HEUR-HIGH-ENTROPY",
                    Severity.Medium,
                    0.5,
                    $"Section PE « {cleanName} » avec entropie élevée ({section.Entropy:F2} bits/octet)."));
                highEntropyReported = true;
            }

            // D01-HEUR-PACKER : nom de section typique d'un packer
            if (!packerReported)
            {
                foreach (var packerName in PackerSectionNames)
                {
                    if (string.Equals(cleanName, packerName, StringComparison.OrdinalIgnoreCase))
                    {
                        findings.Add(new Finding(
                            Guid.NewGuid(),
                            eventId,
                            "D01-HEUR-PACKER",
                            Severity.Low,
                            0.4,
                            $"Section PE « {cleanName} » typique d'un packer détectée."));
                        packerReported = true;
                        break;
                    }
                }
            }

            if (highEntropyReported && packerReported)
                break;
        }

        return findings;
    }

    /// <summary>
    /// Compte les API suspectes distinctes trouvées dans un tampon.
    /// Retourne le nombre d'API distinctes trouvées et la liste de leurs noms.
    /// Visible pour les tests unitaires.
    /// </summary>
    internal static (int Count, List<string> Names) CountSuspiciousApis(ReadOnlySpan<byte> data)
    {
        var found = new List<string>();
        for (var i = 0; i < SuspiciousApiPatterns.Length; i++)
        {
            if (data.IndexOf(SuspiciousApiPatterns[i]) >= 0)
            {
                found.Add(Encoding.ASCII.GetString(SuspiciousApiPatterns[i]));
            }
        }

        return (found.Count, found);
    }

    internal static Finding? AnalyzeSuspiciousApis(ReadOnlySpan<byte> data, Guid eventId)
    {
        var (count, names) = CountSuspiciousApis(data);
        if (count < MinSuspiciousApiCount)
            return null;

        var apiList = string.Join(", ", names);
        return new Finding(
            Guid.NewGuid(),
            eventId,
            "D01-HEUR-SUSPICIOUS-APIS",
            Severity.Medium,
            0.5,
            $"API suspectes détectées ({count}) : {apiList}.");
    }

    /// <summary>
    /// Calcule l'entropie de Shannon d'un tampon d'octets (résultat entre 0 et 8).
    /// Retourne 0 pour un tampon vide.
    /// </summary>
    internal static double Entropy(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            return 0.0;

        Span<int> counts = stackalloc int[256];
        counts.Clear();

        foreach (var b in data)
            counts[b]++;

        var length = (double)data.Length;
        var entropy = 0.0;

        foreach (var count in counts)
        {
            if (count == 0)
                continue;

            var p = count / length;
            entropy -= p * Math.Log2(p);
        }

        return Math.Clamp(entropy, 0.0, 8.0);
    }

    /// <summary>Informations collectées sur une section PE.</summary>
    internal sealed record SectionInfo(string Name, int Size, double Entropy);
}

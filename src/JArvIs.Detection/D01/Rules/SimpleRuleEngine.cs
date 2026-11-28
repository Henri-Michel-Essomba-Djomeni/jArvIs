using System.Buffers;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Rules;

/// <summary>
/// Moteur de règles maison D01 : recherche de motifs binaires (ASCII, UTF-16 LE, hexadécimal)
/// par blocs de 1 Mo avec recouvrement et limite de 50 Mo par fichier.
/// </summary>
public sealed class SimpleRuleEngine : IRuleEngine
{
    private const int BlockSize = 1024 * 1024; // 1 Mo
    private const long MaxScanBytes = 50L * 1024 * 1024; // 50 Mo

    private readonly ILogger<SimpleRuleEngine> _logger;
    private volatile RuleSnapshot _snapshot = RuleSnapshot.Empty;

    public SimpleRuleEngine(ILogger<SimpleRuleEngine> logger)
    {
        _logger = logger;
    }

    public void LoadRules(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            _logger.LogInformation("Dossier de règles D01 absent : {Dossier}. Aucune règle chargée.", folder);
            _snapshot = RuleSnapshot.Empty;
            return;
        }

        var searchDirs = new List<string> { folder };
        var d01Sub = Path.Combine(folder, "d01");
        if (Directory.Exists(d01Sub))
            searchDirs.Add(d01Sub);
        var rulesD01Sub = Path.Combine(folder, "rules", "d01");
        if (Directory.Exists(rulesD01Sub))
            searchDirs.Add(rulesD01Sub);

        var fileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in searchDirs)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (var f in Directory.GetFiles(dir, "*.jvrule.json", SearchOption.TopDirectoryOnly))
                fileSet.Add(f);
        }

        var files = fileSet.ToArray();
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        var compiled = new List<CompiledRule>(files.Length);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var maxPatternLength = 0;
        var totalPatterns = 0;

        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            string json;
            try
            {
                json = File.ReadAllText(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Impossible de lire le fichier de règle {Fichier}.", file);
                continue;
            }

            if (!RuleFile.TryDeserialize(json, _logger, fileName, out var ruleFile) || ruleFile is null)
                continue;

            if (!ruleFile.TryCompile(_logger, fileName, out var rule) || rule is null)
                continue;

            if (!seenIds.Add(rule.Match.RuleId))
            {
                _logger.LogWarning("Règle {Id} ({Fichier}) ignorée : identifiant en doublon.",
                    rule.Match.RuleId, fileName);
                continue;
            }

            compiled.Add(rule);
            totalPatterns += rule.Patterns.Length;
            if (rule.MaxPatternLength > maxPatternLength)
                maxPatternLength = rule.MaxPatternLength;
        }

        _snapshot = new RuleSnapshot(compiled.ToArray(), maxPatternLength, totalPatterns);
        _logger.LogInformation("{Count} règle(s) D01 chargée(s) depuis {Dossier}.", compiled.Count, folder);
    }

    public IReadOnlyList<RuleMatch> ScanFile(string path)
    {
        var snapshot = _snapshot;
        if (snapshot.Rules.Length == 0 || string.IsNullOrWhiteSpace(path))
            return [];

        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 65536);

            return ScanStream(stream, path, snapshot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Fichier illisible lors de l'analyse par règles : {Chemin}.", path);
            return [];
        }
    }

    public IReadOnlyList<RuleMatch> ScanBytes(ReadOnlyMemory<byte> data)
    {
        var snapshot = _snapshot;
        if (snapshot.Rules.Length == 0 || data.IsEmpty)
            return [];

        using var stream = new ReadOnlyMemoryStream(data);
        return ScanStream(stream, "tampon mémoire", snapshot);
    }

    internal IReadOnlyList<RuleMatch> ScanStream(Stream stream, string sourceName)
        => ScanStream(stream, sourceName, _snapshot);

    private IReadOnlyList<RuleMatch> ScanStream(Stream stream, string sourceName, RuleSnapshot snapshot)
    {
        if (snapshot.Rules.Length == 0)
            return [];

        var overlap = Math.Max(0, snapshot.MaxPatternLength - 1);
        var buffer = ArrayPool<byte>.Shared.Rent(BlockSize + overlap);
        using var state = new ScanBuffers(snapshot);

        try
        {
            long totalRead = 0;
            var carry = 0;

            while (totalRead < MaxScanBytes && state.MatchedRuleCount < snapshot.Rules.Length)
            {
                var toRead = (int)Math.Min(BlockSize, MaxScanBytes - totalRead);
                var bytesRead = stream.ReadAtLeast(buffer.AsSpan(carry, toRead), toRead, throwOnEndOfStream: false);
                if (bytesRead == 0)
                    break;

                totalRead += bytesRead;
                var validCount = carry + bytesRead;

                EvaluateBlock(buffer.AsSpan(0, validCount), snapshot, state);

                if (bytesRead < toRead)
                    break;

                carry = overlap > 0 ? Math.Min(validCount, overlap) : 0;
                if (carry > 0)
                    buffer.AsSpan(validCount - carry, carry).CopyTo(buffer.AsSpan(0, carry));
            }

            if (totalRead >= MaxScanBytes && state.MatchedRuleCount < snapshot.Rules.Length)
            {
                var hasMore = stream.CanSeek
                    ? stream.Position < stream.Length
                    : stream.ReadByte() != -1;

                if (hasMore)
                {
                    _logger.LogInformation(
                        "Analyse de {Source} arrêtée à {MaxMo} Mo (limite atteinte).",
                        sourceName, MaxScanBytes / (1024 * 1024));
                }
            }

            return state.Results;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void EvaluateBlock(
        ReadOnlySpan<byte> window,
        RuleSnapshot snapshot,
        ScanBuffers state)
    {
        var rules = snapshot.Rules;
        var patternOffset = 0;

        for (var r = 0; r < rules.Length; r++)
        {
            var rule = rules[r];
            var patterns = rule.Patterns;

            if (state.RuleMatched[r])
            {
                patternOffset += patterns.Length;
                continue;
            }

            if (rule.MatchAll)
            {
                var allMatched = true;
                for (var p = 0; p < patterns.Length; p++)
                {
                    var idx = patternOffset + p;
                    if (!state.PatternMatched[idx])
                    {
                        if (window.IndexOf(patterns[p]) >= 0)
                            state.PatternMatched[idx] = true;
                        else
                            allMatched = false;
                    }
                }

                if (allMatched)
                {
                    state.RuleMatched[r] = true;
                    state.MatchedRuleCount++;
                    state.Results.Add(rule.Match);
                }
            }
            else
            {
                for (var p = 0; p < patterns.Length; p++)
                {
                    if (window.IndexOf(patterns[p]) >= 0)
                    {
                        state.RuleMatched[r] = true;
                        state.MatchedRuleCount++;
                        state.Results.Add(rule.Match);
                        break;
                    }
                }
            }

            patternOffset += patterns.Length;
        }
    }

    private sealed class RuleSnapshot
    {
        public static readonly RuleSnapshot Empty = new([], 0, 0);

        public CompiledRule[] Rules { get; }
        public int MaxPatternLength { get; }
        public int TotalPatterns { get; }

        public RuleSnapshot(CompiledRule[] rules, int maxPatternLength, int totalPatterns)
        {
            Rules = rules;
            MaxPatternLength = maxPatternLength;
            TotalPatterns = totalPatterns;
        }
    }

    private sealed class ScanBuffers : IDisposable
    {
        public bool[] PatternMatched { get; }
        public bool[] RuleMatched { get; }
        public List<RuleMatch> Results { get; }
        public int MatchedRuleCount { get; set; }

        public ScanBuffers(RuleSnapshot snapshot)
        {
            PatternMatched = ArrayPool<bool>.Shared.Rent(snapshot.TotalPatterns);
            RuleMatched = ArrayPool<bool>.Shared.Rent(snapshot.Rules.Length);
            Array.Clear(PatternMatched, 0, snapshot.TotalPatterns);
            Array.Clear(RuleMatched, 0, snapshot.Rules.Length);
            Results = new List<RuleMatch>();
            MatchedRuleCount = 0;
        }

        public void Dispose()
        {
            ArrayPool<bool>.Shared.Return(PatternMatched);
            ArrayPool<bool>.Shared.Return(RuleMatched);
        }
    }

    private sealed class ReadOnlyMemoryStream : Stream
    {
        private readonly ReadOnlyMemory<byte> _data;
        private int _position;

        public ReadOnlyMemoryStream(ReadOnlyMemory<byte> data) => _data = data;

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _data.Length;

        public override long Position
        {
            get => _position;
            set => _position = (int)Math.Clamp(value, 0, _data.Length);
        }

        public override int Read(byte[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> destination)
        {
            var remaining = _data.Length - _position;
            if (remaining <= 0)
                return 0;

            var toCopy = Math.Min(destination.Length, remaining);
            _data.Span.Slice(_position, toCopy).CopyTo(destination);
            _position += toCopy;
            return toCopy;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long newPos = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _data.Length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            Position = newPos;
            return _position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

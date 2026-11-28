using JArvIs.Core.Models;

namespace JArvIs.Detection.D01.Rules;

/// <summary>Règle compilée prête pour la recherche binaire par blocs.</summary>
internal sealed class CompiledRule
{
    public RuleMatch Match { get; }
    public bool MatchAll { get; }
    public byte[][] Patterns { get; }
    public int MaxPatternLength { get; }

    public CompiledRule(RuleMatch match, bool matchAll, byte[][] patterns)
    {
        Match = match;
        MatchAll = matchAll;
        Patterns = patterns;

        var max = 0;
        foreach (var p in patterns)
        {
            if (p.Length > max)
                max = p.Length;
        }
        MaxPatternLength = max;
    }
}

namespace JArvIs.Detection.D01.Rules;

/// <summary>Motif de recherche déclaré dans une règle JSON D01.</summary>
public sealed class RulePattern
{
    public string Type { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

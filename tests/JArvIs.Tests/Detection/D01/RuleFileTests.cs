using System.Text.Json;
using JArvIs.Core.Models;
using JArvIs.Detection.D01.Rules;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class RuleFileTests
{
    [Fact]
    public void TryDeserialize_ValidJson_ReturnsRuleFileWithExpectedValues()
    {
        const string json = """
        {
          "id": "D01-RULE-TEST",
          "description": "Règle de test unitaire",
          "severity": "Critical",
          "match": "all",
          "patterns": [
            { "type": "ascii", "value": "TEST-PATTERN" }
          ]
        }
        """;

        var ok = RuleFile.TryDeserialize(json, NullLogger.Instance, "test.json", out var rule);

        Assert.True(ok);
        Assert.NotNull(rule);
        Assert.Equal("D01-RULE-TEST", rule.Id);
        Assert.Equal("Règle de test unitaire", rule.Description);
        Assert.Equal(Severity.Critical, rule.Severity);
        Assert.Equal("all", rule.Match);
        Assert.Single(rule.Patterns);
        Assert.Equal("ascii", rule.Patterns[0].Type);
        Assert.Equal("TEST-PATTERN", rule.Patterns[0].Value);
    }

    [Fact]
    public void TryDeserialize_IsCaseInsensitiveOnPropertyNames()
    {
        const string json = """
        {
          "ID": "D01-UPPER",
          "DESCRIPTION": "Majuscules",
          "SEVERITY": "High",
          "MATCH": "ANY",
          "PATTERNS": [
            { "TYPE": "HEX", "VALUE": "4D 5A" }
          ]
        }
        """;

        var ok = RuleFile.TryDeserialize(json, NullLogger.Instance, "upper.json", out var rule);

        Assert.True(ok);
        Assert.NotNull(rule);
        Assert.Equal("D01-UPPER", rule.Id);
        Assert.Equal(Severity.High, rule.Severity);
        Assert.Equal("ANY", rule.Match);
        Assert.Single(rule.Patterns);
    }

    [Theory]
    [InlineData("Info", Severity.Info)]
    [InlineData("Low", Severity.Low)]
    [InlineData("Medium", Severity.Medium)]
    [InlineData("High", Severity.High)]
    [InlineData("Critical", Severity.Critical)]
    public void TryDeserialize_MapsAllCoreSeverities(string severityName, Severity expected)
    {
        var json = $$"""
        {
          "id": "RULE-SEV",
          "severity": "{{severityName}}",
          "match": "all",
          "patterns": [ { "type": "ascii", "value": "abc" } ]
        }
        """;

        var ok = RuleFile.TryDeserialize(json, NullLogger.Instance, "sev.json", out var rule);

        Assert.True(ok);
        Assert.NotNull(rule);
        Assert.Equal(expected, rule.Severity);
    }

    [Fact]
    public void TryDeserialize_ReturnsFalse_WhenSeverityIsUnknown()
    {
        const string json = """
        {
          "id": "RULE-BAD-SEV",
          "severity": "SuperDangerousUnknown",
          "match": "all",
          "patterns": [ { "type": "ascii", "value": "abc" } ]
        }
        """;

        var ok = RuleFile.TryDeserialize(json, NullLogger.Instance, "bad_sev.json", out var rule);

        Assert.False(ok);
        Assert.Null(rule);
    }

    [Fact]
    public void TryCompile_ReturnsFalse_WhenIdIsEmpty()
    {
        var rule = new RuleFile
        {
            Id = "   ",
            Severity = Severity.Low,
            Match = "all",
            Patterns = [new RulePattern { Type = "ascii", Value = "abc" }]
        };

        var ok = rule.TryCompile(NullLogger.Instance, "empty_id.json", out var compiled);

        Assert.False(ok);
        Assert.Null(compiled);
    }

    [Fact]
    public void TryCompile_ReturnsFalse_WhenNoPatterns()
    {
        var rule = new RuleFile
        {
            Id = "RULE-NO-PATTERNS",
            Severity = Severity.Low,
            Match = "all",
            Patterns = []
        };

        var ok = rule.TryCompile(NullLogger.Instance, "no_patterns.json", out var compiled);

        Assert.False(ok);
        Assert.Null(compiled);
    }

    [Theory]
    [InlineData("ZZ")]
    [InlineData("4D 5")]
    [InlineData("4D 5G 90")]
    [InlineData("   ")]
    public void TryCompile_ReturnsFalse_WhenHexPatternIsMalformed(string malformedHex)
    {
        var rule = new RuleFile
        {
            Id = "RULE-MALFORMED-HEX",
            Severity = Severity.High,
            Match = "all",
            Patterns = [new RulePattern { Type = "hex", Value = malformedHex }]
        };

        var ok = rule.TryCompile(NullLogger.Instance, "bad_hex.json", out var compiled);

        Assert.False(ok);
        Assert.Null(compiled);
    }

    [Fact]
    public void TryCompile_ReturnsFalse_WhenMatchModeIsInvalid()
    {
        var rule = new RuleFile
        {
            Id = "RULE-BAD-MATCH",
            Severity = Severity.Medium,
            Match = "exact",
            Patterns = [new RulePattern { Type = "ascii", Value = "abc" }]
        };

        var ok = rule.TryCompile(NullLogger.Instance, "bad_match.json", out var compiled);

        Assert.False(ok);
        Assert.Null(compiled);
    }

    [Fact]
    public void TryCompile_ReturnsFalse_WhenPatternTypeIsUnknown()
    {
        var rule = new RuleFile
        {
            Id = "RULE-UNKNOWN-TYPE",
            Severity = Severity.Low,
            Match = "all",
            Patterns = [new RulePattern { Type = "regex", Value = ".*" }]
        };

        var ok = rule.TryCompile(NullLogger.Instance, "unknown_type.json", out var compiled);

        Assert.False(ok);
        Assert.Null(compiled);
    }
}

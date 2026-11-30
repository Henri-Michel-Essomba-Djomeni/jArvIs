using JArvIs.Core.Models;
using JArvIs.Decision.Scoring;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Decision;

public class RiskScorerTests
{
    private readonly RiskScorer _scorer = new(new ScoringWeights());

    private int Score(params Finding[] findings) => _scorer.Compute(findings).Score;

    [Fact]
    public void CaseA_OneHighFinding_Is54() =>
        Assert.Equal(54, Score(TestFindings.New("D01-YARA-EICAR", Severity.High, 0.9)));

    [Fact]
    public void CaseB_OneCriticalFinding_Is85() =>
        Assert.Equal(85, Score(TestFindings.New("D01-YARA-EICAR", Severity.Critical, 1.0)));

    [Fact]
    public void CaseC_ThreeFindingsThreeModules_Is87() =>
        Assert.Equal(87, Score(
            TestFindings.New("D01-HEUR-UNSIGNED", Severity.Medium, 0.8),
            TestFindings.New("D02-PROC-SUSPECT", Severity.High, 0.7),
            TestFindings.New("D03-NET-SUSPECT", Severity.Medium, 0.6)));

    [Fact]
    public void CaseD_MicrosoftSignature_PullsScoreDownToFloorZero() =>
        Assert.Equal(0, Score(
            TestFindings.New("D01-HEUR-UNSIGNED", Severity.Medium, 0.5),
            TestFindings.New("D01-TRUST-MS-SIGNED", Severity.Info, 1.0)));

    [Fact]
    public void CaseE_KnownGoodHash_ForcesZero() =>
        Assert.Equal(0, Score(
            TestFindings.New("D01-YARA-EICAR", Severity.Critical, 1.0),
            TestFindings.New("D02-PROC-SUSPECT", Severity.High, 1.0),
            TestFindings.New("D01-TRUST-KNOWN-GOOD-HASH", Severity.Info, 1.0)));

    [Fact]
    public void CaseF_NoFindings_IsZero() => Assert.Equal(0, Score());

    [Fact]
    public void CorrelationBonus_IsCappedAtThirty()
    {
        var breakdown = _scorer.Compute(new[]
        {
            TestFindings.New("D01-A", Severity.Low, 0.1),
            TestFindings.New("D02-A", Severity.Low, 0.1),
            TestFindings.New("D03-A", Severity.Low, 0.1),
            TestFindings.New("D06-A", Severity.Low, 0.1),
            TestFindings.New("D07-A", Severity.Low, 0.1)
        });

        Assert.Equal(30, breakdown.Bonus);
    }
}
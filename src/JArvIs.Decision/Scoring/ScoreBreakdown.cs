namespace JArvIs.Decision.Scoring;

public sealed record ScoreBreakdown(
    int Score, double Combined, int Bonus, int Penalty, bool ForcedZero, IReadOnlyList<string> Modules);
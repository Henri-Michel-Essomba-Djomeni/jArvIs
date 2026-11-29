namespace JArvIs.Core.Storage;

public static class FeedbackVerdict
{
    public const string FalsePositive = "false_positive";
    public const string ConfirmedThreat = "confirmed_threat";

    public static void EnsureValid(string verdict)
    {
        if (verdict is not (FalsePositive or ConfirmedThreat))
            throw new ArgumentException($"Verdict inconnu : {verdict}", nameof(verdict));
    }
}
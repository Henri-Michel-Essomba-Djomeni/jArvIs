namespace JArvIs.Intelligence.Explanation;

/// <summary>Titre selon le score (24.3) : 0-39, 40-69, 70-100.</summary>
public static class RiskLevel
{
    public static string Title(int score) => score switch
    {
        >= 70 => "Menace probable",
        >= 40 => "Activité suspecte",
        _ => "Activité inhabituelle"
    };
}

namespace JArvIs.UI.ViewModels;

public sealed class ConfirmationViewModel
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["Observe"] = "Observer seulement",
        ["AskUser"] = "Vous demander",
        ["QuarantineFile"] = "Mettre le fichier en quarantaine",
        ["SuspendProcess"] = "Suspendre le processus",
        ["TerminateProcess"] = "Arrêter le processus",
        ["BlockConnection"] = "Bloquer la connexion réseau",
        ["Restore"] = "Restaurer"
    };

    public ConfirmationViewModel(ConfirmationRequestDto request)
    {
        Request = request;
        Actions = request.ProposedActions.Select(a =>
        {
            var raw = a.ToString();
            return Labels.TryGetValue(raw, out var label) ? label : raw;
        }).ToList();
    }

    public ConfirmationRequestDto Request { get; }
    public int RiskScore => Request.RiskScore;
    public string Reasoning => Request.Reasoning;
    public List<string> Actions { get; }
}
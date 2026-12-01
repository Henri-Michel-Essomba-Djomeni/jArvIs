namespace JArvIs.Response.D12;

/// <summary>Les procédures officielles du 25.5, affichées quand jArvIs ne peut pas réinitialiser le compte.</summary>
public static class OfficialProcedures
{
    public static IReadOnlyList<string> All { get; } = new[]
    {
        "Compte Microsoft : réinitialisez le mot de passe depuis un autre appareil, sur la page account.live.com/password/reset.",
        "Compte local avec questions de sécurité : utilisez le lien « Réinitialiser le mot de passe » sur l'écran de connexion.",
        "Autre administrateur de la machine : utilisez cette fonction de jArvIs ou la console « Gestion de l'ordinateur ».",
        "Clé de récupération BitLocker : aka.ms/myrecoverykey (compte Microsoft) ou la clé imprimée ou enregistrée à l'activation.",
        "Sinon : contactez le support du constructeur ou réinstallez Windows."
    };
}
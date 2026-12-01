using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using JArvIs.UI.Services;

namespace JArvIs.UI.ViewModels;

public sealed partial class RecoveryViewModel : PageViewModel
{
    private const int MinPinLength = 8;   // le service impose le minimum réel (recovery.json)

    private readonly IpcClient _ipc;

    public ObservableCollection<string> Codes { get; } = new();
    public ObservableCollection<string> Procedures { get; } = new();

    /// <summary>Procédures officielles (25.5), toujours affichées.</summary>
    public IReadOnlyList<string> OfficialProcedures { get; } = new[]
    {
        "Compte Microsoft : réinitialisez le mot de passe depuis un autre appareil, sur account.live.com/password/reset.",
        "Compte local avec questions de sécurité : utilisez le lien « Réinitialiser le mot de passe » sur l'écran de connexion.",
        "Autre administrateur de la machine : utilisez cet écran ou la console « Gestion de l'ordinateur ».",
        "Clé de récupération BitLocker : aka.ms/myrecoverykey (compte Microsoft) ou la clé imprimée ou enregistrée à l'activation.",
        "Sinon : contactez le support du constructeur ou réinstallez Windows."
    };

    public string DataLossWarning =>
        "Réinitialiser un mot de passe fait perdre l'accès aux fichiers chiffrés avec EFS par ce compte et aux mots de passe " +
        "enregistrés dans Windows (gestionnaire d'identifiants, certificats personnels). BitLocker n'est pas concerné.";

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isEnrolled;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string? _errorMessage;

    // Enrôlement : affichés une seule fois
    [ObservableProperty] private string? _enrollMessage;
    [ObservableProperty] private string? _secretKey;
    [ObservableProperty] private string? _otpAuthUri;

    // Vérification
    [ObservableProperty] private string? _verifyMessage;
    [ObservableProperty] private string? _temporaryPassword;
    [ObservableProperty] private string? _warning;

    public RecoveryViewModel(IpcClient ipc) : base("Récupération")
    {
        _ipc = ipc;
        IsConnected = ipc.IsConnected;

        _ipc.ConnectionChanged += connected =>
            Application.Current.Dispatcher.BeginInvoke(async () =>
            {
                IsConnected = connected;
                if (connected) await LoadStatusAsync();
            });
    }

    // ---- Statut ----

    public async Task LoadStatusAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var answer = await _ipc.RequestAsync("RecoveryEnroll", new { action = "status" });
            IsEnrolled = answer.ValueKind == JsonValueKind.Object && Bool(answer, "enrolled");
            StatusText = IsEnrolled
                ? $"Enrôlé le {EnrolledAt(answer):dd/MM/yyyy HH:mm} · {Int(answer, "unusedCodes")} code(s) de secours non utilisé(s)"
                : "Aucun enrôlement : la récupération n'est pas encore configurée.";
        }
        catch (Exception ex)
        {
            ErrorMessage = Describe(ex);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ---- Enrôlement (25.3) ----

    public async Task EnrollAsync(string pin, string confirmation)
    {
        ClearSecrets();
        if (pin.Length < MinPinLength) { EnrollMessage = ErrorText("pin_too_short", default); return; }
        if (pin != confirmation) { EnrollMessage = "Les deux PIN ne sont pas identiques."; return; }

        var answer = await CallAsync("RecoveryEnroll", new { action = "enroll", pin }, text => EnrollMessage = text);
        if (answer is { } result) ShowEnrollment(result, "Enrôlement enregistré. Notez ces informations maintenant : elles ne seront plus affichées.");
    }

    public async Task RegenerateCodesAsync(string pin)
    {
        ClearSecrets();
        var answer = await CallAsync("RecoveryEnroll", new { action = "regenerateCodes", pin }, text => EnrollMessage = text);
        if (answer is { } result) ShowEnrollment(result, "Nouveaux codes de secours. Les anciens ne fonctionnent plus.");
    }

    private void ShowEnrollment(JsonElement result, string successMessage)
    {
        var error = Text(result, "error");
        if (error is not null) { EnrollMessage = ErrorText(error, result); return; }

        OtpAuthUri = Text(result, "otpAuthUri");
        if (OtpAuthUri is not null)
        {
            var match = Regex.Match(OtpAuthUri, "secret=([A-Z2-7]+)");
            SecretKey = match.Success ? match.Groups[1].Value : null;
        }

        if (result.TryGetProperty("codes", out var codes) && codes.ValueKind == JsonValueKind.Array)
            foreach (var code in codes.EnumerateArray())
                if (code.GetString() is { } text) Codes.Add(text);

        EnrollMessage = successMessage;
        _ = LoadStatusAsync();
    }

    // ---- Vérification et réinitialisation (25.4) ----

    public async Task VerifyAsync(string account, string pin, string factor, string value, string newPassword)
    {
        VerifyMessage = null;
        TemporaryPassword = null;
        Warning = null;
        Procedures.Clear();

        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(value) || pin.Length == 0)
        {
            VerifyMessage = ErrorText("bad_request", default);
            return;
        }

        var payload = new
        {
            account = account.Trim(),
            pin,
            factor,
            value = value.Trim(),
            newPassword = string.IsNullOrEmpty(newPassword) ? null : newPassword
        };
        var answer = await CallAsync("RecoveryVerify", payload, text => VerifyMessage = text);
        if (answer is not { } result) return;

        var error = Text(result, "error");
        if (error is not null)
        {
            VerifyMessage = ErrorText(error, result);
            return;
        }

        Warning = Text(result, "warning");

        if (Bool(result, "reset"))
        {
            TemporaryPassword = Text(result, "temporaryPassword");
            VerifyMessage = TemporaryPassword is null
                ? "Mot de passe réinitialisé. Il devra être changé à la prochaine ouverture de session."
                : "Mot de passe réinitialisé. Voici le mot de passe temporaire : il ne sera plus affiché et devra être changé à la prochaine ouverture de session.";
            _ = LoadStatusAsync();
        }
        else if (result.TryGetProperty("procedures", out var procedures) && procedures.ValueKind == JsonValueKind.Array)
        {
            VerifyMessage = "Ce compte ne peut pas être réinitialisé ici (compte Microsoft, de domaine ou introuvable). Procédures officielles :";
            foreach (var step in procedures.EnumerateArray())
                if (step.GetString() is { } text) Procedures.Add(text);
        }
    }

    /// <summary>Efface de l'écran la clé, les codes et le mot de passe temporaire.</summary>
    public void ClearSecrets()
    {
        SecretKey = null;
        OtpAuthUri = null;
        Codes.Clear();
        TemporaryPassword = null;
        EnrollMessage = null;
    }

    // ---- Aides ----

    /// <summary>Envoie une demande. En cas de problème de communication, appelle onError et renvoie null.</summary>
    private async Task<JsonElement?> CallAsync(string type, object payload, Action<string> onError)
    {
        if (IsBusy) return null;
        IsBusy = true;
        try
        {
            var answer = await _ipc.RequestAsync(type, payload);
            if (answer.ValueKind != JsonValueKind.Object) { onError("Réponse vide du service."); return null; }
            return answer;
        }
        catch (Exception ex)
        {
            onError(Describe(ex));
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Describe(Exception ex) => ex switch
    {
        IpcException { Code: "admin_required" } => "Cette action demande les droits administrateur.",
        IpcException e => $"Le service a refusé la demande ({e.Code}).",
        TimeoutException => "Le service n'a pas répondu à temps.",
        InvalidOperationException or IOException => "Service injoignable.",
        _ => $"Erreur inattendue ({ex.Message})."
    };

    private static string ErrorText(string code, JsonElement answer) => code switch
    {
        "pin_too_short" => $"Le PIN doit contenir au moins {MinPinLength} caractères.",
        "not_enrolled" => "Aucun enrôlement : enrôlez-vous d'abord.",
        "locked" => $"Trop d'échecs : la récupération est verrouillée. Réessayez dans {Int(answer, "minutesLeft")} minute(s).",
        "invalid_credentials" => "Identifiants invalides.",   // on ne dit jamais lequel est faux
        "bad_request" => "Demande incomplète : vérifiez les champs.",
        "account_refused" => "Ce compte système ne peut pas être réinitialisé.",
        "password_rejected" => "Windows a refusé ce mot de passe (longueur ou complexité).",
        "reset_failed" => "La réinitialisation a échoué.",
        _ => $"Erreur du service ({code})."
    };

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32() : 0;

    private static DateTime EnrolledAt(JsonElement e) =>
        Text(e, "enrolledAt") is { } text && DateTimeOffset.TryParse(text, out var date)
            ? date.LocalDateTime : DateTime.MinValue;
}
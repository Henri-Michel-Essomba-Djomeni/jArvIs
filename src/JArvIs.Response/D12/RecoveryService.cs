using System.Security.Cryptography;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Response.D12;

/// <summary>Enrôlement et vérification de la récupération de compte (chapitre 25). Rien de secret n'est jamais journalisé.</summary>
public sealed class RecoveryService
{
    public const string DataLossWarning =
        "Réinitialiser un mot de passe fait perdre l'accès aux fichiers chiffrés avec EFS par ce compte et aux mots de passe " +
        "enregistrés dans Windows (gestionnaire d'identifiants, certificats personnels). BitLocker n'est pas concerné.";

    private const string Category = "Recovery";
    private const string InfoLevel = "Info";
    private const string WarningLevel = "Warning";
    private const string TempPasswordAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private static readonly HashSet<string> RefusedAccounts =
        new(StringComparer.OrdinalIgnoreCase) { "DefaultAccount", "WDAGUtilityAccount", "Guest" };

    private readonly IRecoveryRepository _repo;
    private readonly IJournal _journal;
    private readonly ISecretProtector _protector;
    private readonly ILocalAccountResetter _resetter;
    private readonly RecoveryPolicy _policy;
    private readonly TimeProvider _time;
    private readonly string _machineName;
    private readonly int _pinIterations;
    private readonly int _codeIterations;

    public RecoveryService(
        IRecoveryRepository repo, IJournal journal, ISecretProtector protector, ILocalAccountResetter resetter,
        RecoveryPolicy policy, TimeProvider? time = null, string? machineName = null,
        int pinIterations = PinHasher.PinIterations, int codeIterations = RecoveryCodes.HashIterations)
    {
        _repo = repo;
        _journal = journal;
        _protector = protector;
        _resetter = resetter;
        _policy = policy.Normalized();
        _time = time ?? TimeProvider.System;
        _machineName = machineName ?? Environment.MachineName;
        _pinIterations = pinIterations;
        _codeIterations = codeIterations;
    }

    // ---- status ----

    public async Task<RecoveryStatus> GetStatusAsync(CancellationToken ct)
    {
        var secret = await _repo.GetSecretAsync(ct);
        return secret is null
            ? new RecoveryStatus(false, null, 0)
            : new RecoveryStatus(true, secret.EnrolledAt, await _repo.CountUnusedCodesAsync(ct));
    }

    // ---- enroll (25.3) ----

    public async Task<EnrollmentResult> EnrollAsync(string? pin, CancellationToken ct)
    {
        if (pin is null || pin.Length < _policy.PinMinLength)
            return new EnrollmentResult("pin_too_short", null, null);

        var (pinHash, pinSalt) = PinHasher.Hash(pin, _pinIterations);
        var totpSecret = RandomNumberGenerator.GetBytes(20);
        var codes = RecoveryCodes.GenerateSet();
        var hashedCodes = codes.Select(c => RecoveryCodes.Hash(c, _codeIterations)).ToList();

        try
        {
            var secret = new RecoverySecret(pinHash, pinSalt, _protector.Protect(totpSecret), _time.GetUtcNow());
            await _repo.ReplaceEnrollmentAsync(secret, hashedCodes, ct);

            var uri = $"otpauth://totp/jArvIs:{Uri.EscapeDataString(_machineName)}" +
                      $"?secret={Base32.Encode(totpSecret)}&issuer=jArvIs&digits=6&period=30";

            await LogAsync(InfoLevel, "Enrôlement de récupération créé ou remplacé.", ct);
            return new EnrollmentResult(null, uri, codes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(totpSecret);
        }
    }

    public async Task<EnrollmentResult> RegenerateCodesAsync(string? pin, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var secret = await _repo.GetSecretAsync(ct);
        if (secret is null) return new EnrollmentResult("not_enrolled", null, null);

        var minutesLeft = await MinutesLeftIfLockedAsync(now, ct);
        if (minutesLeft is not null) return new EnrollmentResult("locked", null, null);

        var pinOk = PinHasher.Verify(pin ?? "", secret.PinHash, secret.PinSalt, _pinIterations);
        await _repo.AddAttemptAsync(new RecoveryAttempt(now, "regenerate", pinOk), ct);
        if (!pinOk)
        {
            await LogAsync(WarningLevel, "Régénération des codes de secours refusée : identifiants invalides.", ct);
            return new EnrollmentResult("invalid_credentials", null, null);
        }

        var codes = RecoveryCodes.GenerateSet();
        await _repo.ReplaceCodesAsync(codes.Select(c => RecoveryCodes.Hash(c, _codeIterations)).ToList(), ct);
        await LogAsync(InfoLevel, "Codes de secours régénérés.", ct);
        return new EnrollmentResult(null, null, codes);
    }

    // ---- verify (25.4) ----

    public async Task<VerifyResult> VerifyAsync(RecoveryVerifyRequest request, CancellationToken ct)
    {
        var now = _time.GetUtcNow();

        var secret = await _repo.GetSecretAsync(ct);
        if (secret is null) return VerifyResult.Failure("not_enrolled");

        var factor = request.Factor?.ToLowerInvariant();
        if (factor is not ("totp" or "code") || string.IsNullOrWhiteSpace(request.Account))
            return VerifyResult.Failure("bad_request");

        // 1. Verrouillage : on ne vérifie rien.
        var minutesLeft = await MinutesLeftIfLockedAsync(now, ct);
        if (minutesLeft is not null)
        {
            await LogAsync(WarningLevel, "Tentative de récupération refusée : verrouillage actif.", ct);
            return VerifyResult.Locked(minutesLeft.Value);
        }

        // 2. Les deux facteurs sont toujours calculés : la réponse ne dit pas lequel est faux.
        var pinOk = PinHasher.Verify(request.Pin ?? "", secret.PinHash, secret.PinSalt, _pinIterations);
        var (secondOk, matchedCodeId) = await CheckSecondFactorAsync(factor, request.Value, secret, now, ct);

        var success = pinOk && secondOk;
        // Un code de secours n'est consommé que si le PIN est bon aussi, et une seule fois.
        if (success && matchedCodeId is long codeId && !await _repo.TryMarkCodeUsedAsync(codeId, now, ct))
            success = false;

        // 3. Tentative et journal, sans aucun secret.
        await _repo.AddAttemptAsync(new RecoveryAttempt(now, factor, success), ct);
        if (!success)
        {
            await LogAsync(WarningLevel, "Tentative de récupération échouée.", ct);
            return VerifyResult.Failure("invalid_credentials");
        }

        return await ResetAccountAsync(request, ct);
    }

    private async Task<(bool Ok, long? CodeId)> CheckSecondFactorAsync(
        string factor, string? value, RecoverySecret secret, DateTimeOffset now, CancellationToken ct)
    {
        if (factor == "totp")
        {
            var key = _protector.Unprotect(secret.TotpSecretProtected);
            try { return (Totp.Verify(key, value, now, _policy.TotpToleranceSteps), null); }
            finally { CryptographicOperations.ZeroMemory(key); }
        }

        foreach (var row in await _repo.ListCodesAsync(ct))
        {
            if (row.UsedAt is null && RecoveryCodes.Verify(value, row.CodeHash, row.CodeSalt, _codeIterations))
                return (true, row.Id);
        }
        return (false, null);
    }

    private async Task<VerifyResult> ResetAccountAsync(RecoveryVerifyRequest request, CancellationToken ct)
    {
        var account = request.Account!.Trim();

        if (RefusedAccounts.Contains(account))
        {
            await LogAsync(WarningLevel, $"Réinitialisation refusée : le compte {account} est un compte système.", ct);
            return VerifyResult.Failure("account_refused");
        }

        var generated = string.IsNullOrEmpty(request.NewPassword);
        var password = generated ? GenerateTemporaryPassword() : request.NewPassword!;

        switch (_resetter.Reset(account, password, _policy.ForceChangeAtLogon))
        {
            case AccountResetOutcome.Done:
                await LogAsync(InfoLevel, $"Mot de passe du compte {account} réinitialisé.", ct);
                return VerifyResult.Done(generated ? password : null);

            case AccountResetOutcome.NotFound:
                await LogAsync(InfoLevel, $"Compte {account} introuvable ou non local : procédures officielles renvoyées.", ct);
                return VerifyResult.OfficialProcedures(OfficialProcedures.All);

            case AccountResetOutcome.PasswordRejected:
                await LogAsync(WarningLevel, $"Réinitialisation du compte {account} refusée : mot de passe non conforme.", ct);
                return VerifyResult.Failure("password_rejected");

            default:
                await LogAsync(WarningLevel, $"Réinitialisation du compte {account} impossible.", ct);
                return VerifyResult.Failure("reset_failed");
        }
    }

    // ---- verrouillage ----

    /// <summary>Si les échecs des lockoutMinutes dernières minutes atteignent maxAttempts : minutes restantes, sinon null.</summary>
    private async Task<int?> MinutesLeftIfLockedAsync(DateTimeOffset now, CancellationToken ct)
    {
        var window = TimeSpan.FromMinutes(_policy.LockoutMinutes);
        var failures = (await _repo.ListAttemptsSinceAsync(now - window, ct))
            .Where(a => !a.Success).OrderBy(a => a.Timestamp).ToList();

        if (failures.Count < _policy.MaxAttempts) return null;

        // Le blocage se lève quand assez d'échecs sont sortis de la fenêtre.
        var unlockAt = failures[failures.Count - _policy.MaxAttempts].Timestamp + window;
        return Math.Max(1, (int)Math.Ceiling((unlockAt - now).TotalMinutes));
    }

    // ---- utilitaires ----

    /// <summary>16 caractères (lettres et chiffres), avec au moins une majuscule, une minuscule et un chiffre.</summary>
    private static string GenerateTemporaryPassword()
    {
        while (true)
        {
            var chars = new char[16];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = TempPasswordAlphabet[RandomNumberGenerator.GetInt32(TempPasswordAlphabet.Length)];

            if (chars.Any(char.IsAsciiLetterUpper) && chars.Any(char.IsAsciiLetterLower) && chars.Any(char.IsAsciiDigit))
                return new string(chars);
        }
    }

    private Task LogAsync(string level, string message, CancellationToken ct) =>
        _journal.AppendAsync(new JournalEntry(Guid.NewGuid(), _time.GetUtcNow(), level, Category, message, null, null), ct);
}
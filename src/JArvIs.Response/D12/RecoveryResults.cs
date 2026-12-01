namespace JArvIs.Response.D12;

public sealed record RecoveryStatus(bool Enrolled, DateTimeOffset? EnrolledAt, int UnusedCodes);

/// <summary>Résultat de l'enrôlement ou de la régénération. L'adresse et les codes ne sont donnés qu'une seule fois.</summary>
public sealed record EnrollmentResult(string? Error, string? OtpAuthUri, IReadOnlyList<string>? Codes);

public sealed record RecoveryVerifyRequest(string? Account, string? Pin, string? Factor, string? Value, string? NewPassword);

/// <summary>
/// Error : locked, invalid_credentials, not_enrolled, bad_request, account_refused, password_rejected, reset_failed.
/// Succès : Reset = true (avec TemporaryPassword si jArvIs l'a généré). Compte introuvable : Procedures renseigné.
/// </summary>
public sealed record VerifyResult(
    string? Error, int? MinutesLeft, bool Reset, IReadOnlyList<string>? Procedures,
    string? TemporaryPassword, string? Warning)
{
    public static VerifyResult Failure(string error) => new(error, null, false, null, null, null);
    public static VerifyResult Locked(int minutesLeft) => new("locked", minutesLeft, false, null, null, null);
    public static VerifyResult Done(string? temporaryPassword) =>
        new(null, null, true, null, temporaryPassword, RecoveryService.DataLossWarning);
    public static VerifyResult OfficialProcedures(IReadOnlyList<string> procedures) =>
        new(null, null, false, procedures, null, RecoveryService.DataLossWarning);
}
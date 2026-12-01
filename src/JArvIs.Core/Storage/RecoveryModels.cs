namespace JArvIs.Core.Storage;

/// <summary>L'enrôlement de récupération (table recovery_secrets, une seule ligne).</summary>
public sealed record RecoverySecret(
    byte[] PinHash, byte[] PinSalt, byte[] TotpSecretProtected, DateTimeOffset EnrolledAt);

/// <summary>Une empreinte de code de secours (table recovery_codes). UsedAt vide : code encore valable.</summary>
public sealed record RecoveryCodeRow(long Id, byte[] CodeHash, byte[] CodeSalt, DateTimeOffset? UsedAt);

/// <summary>Une tentative de vérification (table recovery_attempts).</summary>
public sealed record RecoveryAttempt(DateTimeOffset Timestamp, string Method, bool Success);
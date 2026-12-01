namespace JArvIs.Intelligence.Correlation;

/// <summary>Un processus connu de l'arbre (voir 13.4).</summary>
public sealed record ProcessNode(int Pid, int ParentPid, DateTimeOffset StartTimeUtc, string? Path);

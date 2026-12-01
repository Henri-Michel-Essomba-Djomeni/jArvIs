namespace JArvIs.Core.Ipc;

/// <summary>Erreur attendue d'un gestionnaire : le code est renvoyé tel quel au client ({ "error": code }).</summary>
public sealed class IpcException : Exception
{
    public IpcException(string code, string? message = null) : base(message ?? code) => Code = code;

    public string Code { get; }
}
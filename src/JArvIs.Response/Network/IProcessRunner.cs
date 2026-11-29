namespace JArvIs.Response.Network;

public interface IProcessRunner
{
    /// <summary>Lance un programme avec une liste d'arguments (jamais une chaîne de commande) et attend sa fin.</summary>
    Task<ProcessOutput> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken ct);
}
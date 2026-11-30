using System.Collections.Concurrent;
using JArvIs.Response.Network;

namespace JArvIs.Tests.Helpers;

internal sealed record RunnerCall(string FileName, IReadOnlyList<string> Arguments);

/// <summary>Remplace netsh : enregistre les appels et répond selon la fonction donnée (succès par défaut).</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly ConcurrentQueue<RunnerCall> _calls = new();
    private readonly Func<IReadOnlyList<string>, ProcessOutput> _respond;

    public FakeProcessRunner(Func<IReadOnlyList<string>, ProcessOutput>? respond = null) =>
        _respond = respond ?? (_ => new ProcessOutput(0, "Ok.", ""));

    public IReadOnlyList<RunnerCall> Calls => _calls.ToArray();

    public Task<ProcessOutput> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        _calls.Enqueue(new RunnerCall(fileName, arguments.ToArray()));
        return Task.FromResult(_respond(arguments));
    }
}
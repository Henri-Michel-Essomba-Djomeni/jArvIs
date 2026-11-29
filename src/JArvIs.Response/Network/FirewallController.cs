using System.Net;
using JArvIs.Decision.Safety;

namespace JArvIs.Response.Network;

/// <summary>Règles pare-feu sortantes « jArvIs-block-&lt;actionId&gt; » via netsh (11.6). Cible : une IP publique uniquement.</summary>
public sealed class FirewallController
{
    public const string RulePrefix = "jArvIs-block-";

    private readonly IProcessRunner _runner;
    private readonly string _netsh;

    public FirewallController(IProcessRunner runner, string? netshPath = null)
    {
        _runner = runner;
        _netsh = netshPath ?? Path.Combine(Environment.SystemDirectory, "netsh.exe");
    }

    public static string RuleName(Guid actionId) => $"{RulePrefix}{actionId}";

    public async Task<FirewallResult> BlockAsync(Guid actionId, IPAddress address, CancellationToken ct)
    {
        // Seconde barrière après le PreconditionChecker : l'agent ne doit jamais couper la machine de son réseau.
        if (!NetworkAddress.IsPublic(address))
            return FirewallResult.Failed("adresse locale refusée");

        var name = RuleName(actionId);
        var output = await _runner.RunAsync(_netsh, new[]
        {
            "advfirewall", "firewall", "add", "rule",
            $"name={name}", "dir=out", "action=block", $"remoteip={address}"
        }, ct);

        return output.ExitCode == 0
            ? FirewallResult.Ok($"règle {name} créée")
            : FirewallResult.Failed($"netsh a échoué (code {output.ExitCode}) : {Describe(output)}");
    }

    public async Task<FirewallResult> UnblockAsync(Guid actionId, CancellationToken ct)
    {
        var name = RuleName(actionId);
        var output = await _runner.RunAsync(_netsh, new[]
        {
            "advfirewall", "firewall", "delete", "rule", $"name={name}"
        }, ct);

        if (output.ExitCode == 0)
            return FirewallResult.Ok($"règle {name} supprimée");

        // Échec : la règle a peut-être déjà disparu (le message de netsh dépend de la langue de Windows).
        var check = await _runner.RunAsync(_netsh, new[]
        {
            "advfirewall", "firewall", "show", "rule", $"name={name}"
        }, ct);

        return check.ExitCode != 0
            ? FirewallResult.Ok($"règle {name} déjà absente")
            : FirewallResult.Failed($"netsh a échoué (code {output.ExitCode}) : {Describe(output)}");
    }

    private static string Describe(ProcessOutput output)
    {
        var text = string.IsNullOrWhiteSpace(output.StandardError) ? output.StandardOutput : output.StandardError;
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return line.Length > 200 ? line[..200] : line;
    }
}
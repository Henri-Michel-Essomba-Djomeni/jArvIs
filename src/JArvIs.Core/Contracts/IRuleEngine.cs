using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IRuleEngine
{
    void LoadRules(string folder);
    IReadOnlyList<RuleMatch> ScanFile(string path);
    IReadOnlyList<RuleMatch> ScanBytes(ReadOnlyMemory<byte> data);
}
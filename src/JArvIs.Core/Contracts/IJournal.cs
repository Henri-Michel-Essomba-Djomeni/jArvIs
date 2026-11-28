using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IJournal
{
    Task AppendAsync(JournalEntry entry, CancellationToken ct);
    Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery query, CancellationToken ct);
}
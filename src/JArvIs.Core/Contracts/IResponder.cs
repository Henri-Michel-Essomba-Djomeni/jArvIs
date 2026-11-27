using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IResponder
{
    Task<ActionResult> ExecuteAsync(ResponseRequest request, CancellationToken ct);
    Task<ActionResult> UndoAsync(Guid actionId, CancellationToken ct);
}
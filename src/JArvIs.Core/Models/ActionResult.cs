namespace JArvIs.Core.Models;

public sealed record ActionResult(Guid ActionId, bool Success, string Message, bool Reversible);
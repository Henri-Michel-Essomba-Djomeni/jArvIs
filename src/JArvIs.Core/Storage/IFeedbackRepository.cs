namespace JArvIs.Core.Storage;

public interface IFeedbackRepository
{
    Task AddAsync(FeedbackEntry entry, CancellationToken ct);

    /// <summary>Verdicts depuis une date (ou tous), du plus ancien au plus récent : matière du chapitre 14.</summary>
    Task<IReadOnlyList<FeedbackEntry>> ListAsync(DateTimeOffset? since, CancellationToken ct);
}
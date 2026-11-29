using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Advice;

/// <summary>
/// Service de sélection et de suivi des conseils de sécurité (chapitre 24.7).
/// Un conseil est une suggestion lue uniquement, jamais une action.
/// </summary>
public sealed class AdviceService : IDisposable
{
    public const int MaxRephrasedLength = 400;

    private static readonly TimeSpan RepeatCooldown = TimeSpan.FromDays(7);
    private static readonly TimeSpan DefaultRephraseTimeout = TimeSpan.FromSeconds(5);

    private readonly AdviceConfigProvider _configProvider;
    private readonly IAuditSource _auditSource;
    private readonly HabitCatalog _habitCatalog;
    private readonly IAdviceLog _adviceLog;
    private readonly IAdviceRephraser _rephraser;
    private readonly ILogger<AdviceService> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _rephraseTimeout;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Advice? _pendingAdvice;
    private DateTimeOffset? _lastSelectionUtc;

    public AdviceService(
        AdviceConfigProvider configProvider,
        IAuditSource auditSource,
        HabitCatalog habitCatalog,
        IAdviceLog adviceLog,
        IAdviceRephraser rephraser,
        ILogger<AdviceService> logger,
        TimeProvider? timeProvider = null,
        TimeSpan? rephraseTimeout = null)
    {
        _configProvider = configProvider;
        _auditSource = auditSource;
        _habitCatalog = habitCatalog;
        _adviceLog = adviceLog;
        _rephraser = rephraser;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _rephraseTimeout = rephraseTimeout ?? DefaultRephraseTimeout;
    }

    /// <summary>
    /// Retourne le conseil en attente ou en sélectionne un nouveau si les conditions le permettent.
    /// Ne propage jamais d'exception vers l'appelant.
    /// </summary>
    public async Task<Advice?> GetAdviceAsync(bool onUiLaunch = false, CancellationToken ct = default)
    {
        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var config = _configProvider.Get();
                if (!config.Enabled)
                    return null;

                var localNow = _timeProvider.GetLocalNow();
                if (config.IsInQuietHours(TimeOnly.FromDateTime(localNow.DateTime)))
                    return null;

                IReadOnlyList<AdviceCandidate>? cachedAudit = null;

                if (_pendingAdvice is { } pending)
                {
                    if (!IsCategoryEnabled(config, pending.Category))
                    {
                        _pendingAdvice = null;
                    }
                    else if (string.Equals(pending.Category, "audit", StringComparison.Ordinal))
                    {
                        cachedAudit = await _auditSource.GetCandidatesAsync(ct).ConfigureAwait(false);
                        if (!cachedAudit.Any(a => string.Equals(a.Id, pending.Id, StringComparison.Ordinal)))
                            _pendingAdvice = null;
                    }

                    if (_pendingAdvice is not null)
                        return _pendingAdvice;
                }

                var nowUtc = _timeProvider.GetUtcNow().ToUniversalTime();
                var frequency = TimeSpan.FromHours(config.FrequencyHours);
                if (!onUiLaunch && _lastSelectionUtc is { } lastSelection && nowUtc - lastSelection < frequency)
                    return null;

                var candidate = await SelectCandidateAsync(config, cachedAudit, nowUtc, ct).ConfigureAwait(false);
                if (candidate is null)
                    return null;

                var text = await RephraseSafeAsync(candidate, ct).ConfigureAwait(false);
                var advice = new Advice(candidate.Id, candidate.Category, text, candidate.Category, nowUtc);

                await _adviceLog.RecordAsync(advice.Id, nowUtc, AdviceStatus.Shown, ct).ConfigureAwait(false);
                _pendingAdvice = advice;
                _lastSelectionUtc = nowUtc;

                return advice;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D11 : erreur inattendue dans AdviceService.GetAdviceAsync.");
            return null;
        }
    }

    /// <summary>
    /// Enregistre le retour utilisateur (lu ou ignoré) pour un conseil existant.
    /// Retourne false si l'identifiant ou le statut est invalide ; ne lève jamais d'exception.
    /// </summary>
    public async Task<bool> MarkAsync(string adviceId, AdviceStatus status, CancellationToken ct = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(adviceId))
                return false;

            if (status is not (AdviceStatus.Read or AdviceStatus.Ignored))
            {
                _logger.LogWarning("D11 : statut de marquage non autorisé ({Status}) pour {Id}.", status, adviceId);
                return false;
            }

            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var trimmedId = adviceId.Trim();
                if (!string.Equals(trimmedId, adviceId, StringComparison.Ordinal))
                    return false;

                if (!await IsKnownAdviceIdAsync(trimmedId, ct).ConfigureAwait(false))
                {
                    _logger.LogWarning("D11 : identifiant de conseil inconnu lors du marquage : {Id}.", trimmedId);
                    return false;
                }

                var nowUtc = _timeProvider.GetUtcNow().ToUniversalTime();
                await _adviceLog.RecordAsync(trimmedId, nowUtc, status, ct).ConfigureAwait(false);

                if (_pendingAdvice is not null &&
                    string.Equals(_pendingAdvice.Id, trimmedId, StringComparison.Ordinal))
                {
                    _pendingAdvice = null;
                }

                return true;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D11 : erreur lors du marquage du conseil {Id}.", adviceId);
            return false;
        }
    }

    private async Task<AdviceCandidate?> SelectCandidateAsync(
        AdviceConfig config,
        IReadOnlyList<AdviceCandidate>? preloadedAudit,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (config.Categories.Audit)
        {
            var auditCandidates = preloadedAudit ?? await _auditSource.GetCandidatesAsync(ct).ConfigureAwait(false);
            foreach (var candidate in auditCandidates)
            {
                if (!await IsBlockedAsync(candidate.Id, nowUtc, ct).ConfigureAwait(false))
                    return candidate;
            }
        }

        if (config.Categories.Habits)
        {
            var habitCandidates = _habitCatalog.GetAll();
            foreach (var candidate in habitCandidates)
            {
                if (!await IsBlockedAsync(candidate.Id, nowUtc, ct).ConfigureAwait(false))
                    return candidate;
            }
        }

        return null;
    }

    private async Task<bool> IsBlockedAsync(string adviceId, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var entry = await _adviceLog.GetLatestAsync(adviceId, ct).ConfigureAwait(false);
        if (entry is null)
            return false;

        // Ignoré ET lu ne sont pas répétés avant 7 jours (hypothèse documentée pour "lu").
        if (entry.Status is AdviceStatus.Ignored or AdviceStatus.Read)
            return nowUtc - entry.TimestampUtc < RepeatCooldown;

        return false;
    }

    private async Task<bool> IsKnownAdviceIdAsync(string adviceId, CancellationToken ct)
    {
        if (_pendingAdvice is not null && string.Equals(_pendingAdvice.Id, adviceId, StringComparison.Ordinal))
            return true;

        if (await _adviceLog.GetLatestAsync(adviceId, ct).ConfigureAwait(false) is not null)
            return true;

        if (_habitCatalog.Contains(adviceId))
            return true;

        var audit = await _auditSource.GetCandidatesAsync(ct).ConfigureAwait(false);
        return audit.Any(c => string.Equals(c.Id, adviceId, StringComparison.Ordinal));
    }

    private async Task<string> RephraseSafeAsync(AdviceCandidate candidate, CancellationToken ct)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_rephraseTimeout);

            // Seul le texte du conseil est transmis ; aucun détail ni chemin n'existe dans AdviceCandidate.
            var safeCopy = new AdviceCandidate(candidate.Id, candidate.Category, candidate.FallbackText, candidate.Priority);
            var rephrased = await _rephraser.RephraseAsync(safeCopy, timeoutCts.Token).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(rephrased))
                return candidate.FallbackText;

            var trimmed = rephrased.Trim();
            if (trimmed.Length > MaxRephrasedLength)
            {
                _logger.LogDebug("D11 : texte reformulé trop long ({Longueur} > {Max}), texte de repli utilisé.",
                    trimmed.Length, MaxRephrasedLength);
                return candidate.FallbackText;
            }

            return trimmed;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("D11 : délai dépassé lors de la reformulation de {Id}, texte de repli utilisé.", candidate.Id);
            return candidate.FallbackText;
        }
        catch (OperationCanceledException)
        {
            return candidate.FallbackText;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D11 : erreur de reformulation pour {Id}, texte de repli utilisé.", candidate.Id);
            return candidate.FallbackText;
        }
    }

    private static bool IsCategoryEnabled(AdviceConfig config, string category) =>
        category switch
        {
            "audit" => config.Categories.Audit,
            "habits" => config.Categories.Habits,
            _ => false
        };

    public void Dispose() => _gate.Dispose();
}

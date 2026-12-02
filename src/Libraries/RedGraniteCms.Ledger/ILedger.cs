namespace RedGraniteCms.Ledger;

public interface ILedger
{
    /// <summary>Validates against the Kind's rules and appends one entry.</summary>
    Task<LedgerEntry> AppendAsync(LedgerDraft draft, CancellationToken cancellationToken = default);

    /// <summary>The newest entry for a Kind and Key, optionally for one subject. Null when none exists.</summary>
    Task<LedgerEntry?> LatestAsync(string kind, string key, string? subjectItemId = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LedgerEntry>> HistoryAsync(LedgerQuery query, CancellationToken cancellationToken = default);

    /// <summary>Deletes entries whose ExpiresAt has passed. Returns the number deleted.</summary>
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}

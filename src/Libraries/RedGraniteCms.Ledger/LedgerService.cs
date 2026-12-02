using Microsoft.EntityFrameworkCore;

namespace RedGraniteCms.Ledger;

public sealed class LedgerService<TContext> : ILedger where TContext : DbContext
{
    private readonly TContext _db;
    private readonly LedgerKindRegistry _kinds;
    private readonly TimeProvider _clock;

    public LedgerService(TContext db, LedgerKindRegistry kinds, TimeProvider clock)
    {
        _db = db;
        _kinds = kinds;
        _clock = clock;
    }

    public async Task<LedgerEntry> AppendAsync(LedgerDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var kind = _kinds.Get(draft.Kind);
        var problems = kind.Check(draft);
        if (problems.Count > 0)
            throw new LedgerValidationException(draft.Kind, problems);

        var now = _clock.GetUtcNow();
        var occurredAt = draft.OccurredAt ?? now;
        var expiresAt = draft.ExpiresAt ?? (kind.RetentionDays is int days ? occurredAt.AddDays(days) : (DateTimeOffset?)null);

        var entry = LedgerEntry.Create(draft, occurredAt, now, expiresAt);
        _db.Set<LedgerEntry>().Add(entry);
        await _db.SaveChangesAsync(cancellationToken);
        return entry;
    }

    public Task<LedgerEntry?> LatestAsync(string kind, string key, string? subjectItemId = null, CancellationToken cancellationToken = default)
    {
        var query = _db.Set<LedgerEntry>().AsNoTracking().Where(e => e.Kind == kind && e.Key == key);
        if (subjectItemId is not null)
            query = query.Where(e => e.SubjectItemId == subjectItemId);

        return query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.RecordedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LedgerEntry>> HistoryAsync(LedgerQuery query, CancellationToken cancellationToken = default)
    {
        var q = _db.Set<LedgerEntry>().AsNoTracking().Where(e => e.Kind == query.Kind);
        if (query.Key is not null) q = q.Where(e => e.Key == query.Key);
        if (query.SubjectItemId is not null) q = q.Where(e => e.SubjectItemId == query.SubjectItemId);
        if (query.From is { } from) q = q.Where(e => e.OccurredAt >= from.ToUniversalTime());
        if (query.To is { } to) q = q.Where(e => e.OccurredAt <= to.ToUniversalTime());

        var ordered = query.NewestFirst
            ? q.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.RecordedAt)
            : q.OrderBy(e => e.OccurredAt).ThenBy(e => e.RecordedAt);

        var take = Math.Clamp(query.Take, 1, 1000);
        return await ordered.Skip(Math.Max(0, query.Skip)).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow();
        var expired = await _db.Set<LedgerEntry>()
            .Where(e => e.ExpiresAt != null && e.ExpiresAt <= now)
            .ToListAsync(cancellationToken);

        if (expired.Count == 0)
            return 0;

        _db.Set<LedgerEntry>().RemoveRange(expired);
        await _db.SaveChangesAsync(cancellationToken);
        return expired.Count;
    }
}

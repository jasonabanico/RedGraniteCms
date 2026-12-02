using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RedGraniteCms.Ledger;

/// <summary>
/// Refuses any save that edits a ledger entry, or deletes one that has not expired.
/// Add it with <see cref="LedgerModelBuilderExtensions.UseLedger"/>.
/// </summary>
public sealed class LedgerAppendOnlyInterceptor : SaveChangesInterceptor
{
    private readonly TimeProvider _clock;

    public LedgerAppendOnlyInterceptor(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Check(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Check(DbContext? context)
    {
        if (context is null) return;

        var now = _clock.GetUtcNow();
        foreach (EntityEntry<LedgerEntry> entry in context.ChangeTracker.Entries<LedgerEntry>())
        {
            if (entry.State == EntityState.Modified)
                throw new InvalidOperationException("Ledger entries cannot be changed. Append a new entry instead.");

            if (entry.State == EntityState.Deleted && !(entry.Entity.ExpiresAt is { } expires && expires <= now))
                throw new InvalidOperationException("Ledger entries can be deleted only after they expire.");
        }
    }
}

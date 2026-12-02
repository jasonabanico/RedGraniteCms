using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace RedGraniteCms.Ledger;

public static class LedgerModelBuilderExtensions
{
    /// <summary>Maps <see cref="LedgerEntry"/>. Call from the host DbContext's OnModelCreating.</summary>
    public static ModelBuilder ConfigureLedger(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LedgerEntry>(b =>
        {
            b.ToTable("LedgerEntries");
            b.HasKey(e => e.Id);

            b.Property(e => e.Kind).HasMaxLength(64).IsRequired();
            b.Property(e => e.SubjectItemId).HasMaxLength(64);
            b.Property(e => e.Key).HasMaxLength(256);
            b.Property(e => e.Text).HasMaxLength(512);
            b.Property(e => e.ActorId).HasMaxLength(128);
            b.Property(e => e.Number).HasPrecision(18, 4);

            b.Property(e => e.Data)
                .HasColumnType("jsonb")
                .HasConversion(
                    v => v.ToJsonString(null),
                    v => JsonNode.Parse(v, null, default)!.AsObject());

            b.HasIndex(e => new { e.Kind, e.SubjectItemId, e.OccurredAt });
            b.HasIndex(e => new { e.Kind, e.Key, e.OccurredAt });
            b.HasIndex(e => new { e.Kind, e.Number });
            b.HasIndex(e => e.ExpiresAt).HasFilter("\"ExpiresAt\" IS NOT NULL");
        });

        return modelBuilder;
    }

    /// <summary>Adds the append-only guard to a DbContext's options.</summary>
    public static DbContextOptionsBuilder UseLedger(this DbContextOptionsBuilder options, TimeProvider? clock = null) =>
        options.AddInterceptors(new LedgerAppendOnlyInterceptor(clock));
}

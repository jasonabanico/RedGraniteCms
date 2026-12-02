using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RedGraniteCms.Ledger;
using RedGraniteCms.Search;
using RedGraniteCms.Server.Core.Models;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RedGraniteCms.Server.Data;

public class AppDbContext : IdentityDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Item> Items { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var item = modelBuilder.Entity<Item>();

        item.HasKey(e => e.Id);

        // Indexes
        item.HasIndex(e => e.OwnerId);
        item.HasIndex(e => e.Slug);
        item.HasIndex(e => new { e.OwnerId, e.ContentType });
        item.HasIndex(e => new { e.OwnerId, e.CreatedAt });
        item.HasIndex(e => new { e.Status, e.Visibility });
        item.HasIndex(e => e.LastModifiedAt);

        // Value converters for complex types
        var jsonOptions = new JsonSerializerOptions();

        item.Property(e => e.Metadata)
            .HasColumnType("jsonb")
            .HasConversion(
                v => v.ToJsonString(null),
                v => JsonNode.Parse(v, null, default)!.AsObject());

        item.Property(e => e.Tags)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v.ToList(), jsonOptions),
                v => (IReadOnlySet<string>)new HashSet<string>(
                    JsonSerializer.Deserialize<List<string>>(v, jsonOptions) ?? new List<string>(),
                    StringComparer.OrdinalIgnoreCase));

        item.Property(e => e.AncestorIds)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, jsonOptions),
                v => (IReadOnlyList<string>)(JsonSerializer.Deserialize<List<string>>(v, jsonOptions) ?? new List<string>()));

        // Append-only events and the derived search index live beside Items.
        modelBuilder.ConfigureLedger();
        modelBuilder.ConfigureSearch();
    }
}

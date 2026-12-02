using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace RedGraniteCms.Search;

public static class SearchModelBuilderExtensions
{
    /// <summary>
    /// Maps <see cref="SearchDocument"/> to PostgreSQL. Call from the host DbContext's OnModelCreating.
    /// The text search configuration must match <see cref="SearchOptions.TextSearchConfig"/>.
    /// </summary>
    public static ModelBuilder ConfigureSearch(this ModelBuilder modelBuilder, string textSearchConfig = "english")
    {
        modelBuilder.Entity<SearchDocument>(b =>
        {
            b.ToTable(SearchSqlBuilder.Table);
            b.HasKey(d => new { d.SiteKey, d.ItemId, d.Language });

            b.Property(d => d.SiteKey).HasMaxLength(64);
            b.Property(d => d.ItemId).HasMaxLength(64);
            b.Property(d => d.Language).HasMaxLength(16);
            b.Property(d => d.ContentType).HasMaxLength(64).IsRequired();
            b.Property(d => d.Slug).HasMaxLength(256);
            b.Property(d => d.Url).HasMaxLength(1024);
            b.Property(d => d.Title).HasMaxLength(512).IsRequired();
            b.Property(d => d.Visibility).HasMaxLength(16).IsRequired();
            b.Property(d => d.AccessKey).HasMaxLength(128);

            b.Property(d => d.Extras)
                .HasColumnType("jsonb")
                .HasConversion(
                    v => v.ToJsonString(null),
                    v => JsonNode.Parse(v, null, default)!.AsObject());

            b.HasGeneratedTsVectorColumn(d => d.SearchVector, textSearchConfig, d => new { d.Title, d.SearchText })
                .HasIndex(d => d.SearchVector)
                .HasMethod("GIN");

            b.HasIndex(d => new { d.SiteKey, d.ContentType, d.PublishedAt });
            b.HasIndex(d => new { d.SiteKey, d.Visibility });
            b.HasIndex(d => new { d.Latitude, d.Longitude }).HasFilter("\"Latitude\" IS NOT NULL");
        });

        return modelBuilder;
    }
}

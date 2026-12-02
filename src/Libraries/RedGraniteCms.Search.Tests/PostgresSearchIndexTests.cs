using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace RedGraniteCms.Search.Tests;

/// <summary>
/// Runs against a real PostgreSQL database. Set PGTEST_CONNECTION to a connection string whose database name
/// ends in "_test"; the tests drop and recreate that database. Without it every test returns without running.
/// Example: docker run -e POSTGRES_PASSWORD=pw -p 5433:5432 postgres:16, then
/// PGTEST_CONNECTION="Host=localhost;Port=5433;Database=search_test;Username=postgres;Password=pw"
/// </summary>
public class PostgresSearchIndexTests : IAsyncLifetime
{
    private sealed class TestDb : DbContext
    {
        public TestDb(DbContextOptions<TestDb> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ConfigureSearch();
    }

    private static readonly string? Connection = Environment.GetEnvironmentVariable("PGTEST_CONNECTION");

    private TestDb? _db;
    private PostgresSearchIndex<TestDb>? _index;
    private readonly SearchSchemaRegistry _schemas = TestSchemas.Create();

    public async Task InitializeAsync()
    {
        if (Connection is null) return;

        var database = new Npgsql.NpgsqlConnectionStringBuilder(Connection).Database ?? string.Empty;
        if (!database.EndsWith("_test", StringComparison.Ordinal))
            throw new InvalidOperationException("PGTEST_CONNECTION must name a database ending in _test. The tests drop it.");

        _db = new TestDb(new DbContextOptionsBuilder<TestDb>().UseNpgsql(Connection).Options);
        await _db.Database.EnsureDeletedAsync();
        await _db.Database.EnsureCreatedAsync();
        foreach (var statement in SearchSlotIndexes.Statements(_schemas))
            await _db.Database.ExecuteSqlRawAsync(statement);

        _index = new PostgresSearchIndex<TestDb>(_db, _schemas, Options.Create(new SearchOptions()));
    }

    public async Task DisposeAsync()
    {
        if (_db is not null) await _db.DisposeAsync();
    }

    private SearchDocumentBuilder Project(string id, string title) =>
        new SearchDocumentBuilder(_schemas, "phil", "project", id)
            .Display(id, "/projects/" + id, title)
            .Dates(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

    private async Task SeedAsync()
    {
        await _index!.UpsertAsync(Project("glam", "Glam Residences").Text("condominium near EDSA with a pool deck")
            .Term("developer", "smdc").Term("district", "quezon-city").Number("priceMinPhp", 6_400_000m).Number("areaMinM2", 23.72m)
            .Flag("rfo", false).Place(14.6577, 121.0334).Build());

        await _index.UpsertAsync(Project("jade", "Jade Residences").Text("tower on Chino Roces Avenue in Makati")
            .Term("developer", "smdc").Term("district", "makati").Number("priceMinPhp", 9_000_000m)
            .Flag("rfo", true).Place(14.5547, 121.0244).Build());

        await _index.UpsertAsync(new SearchDocumentBuilder(_schemas, "phil", "guide", "g1")
            .Display("buy-from-abroad", "/guides/buy-from-abroad", "Buying a condo from abroad")
            .Text("steps for overseas Filipinos to reserve a condominium")
            .Term("topic", "buying").Term("country", "australia")
            .Dates(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)).Build());

        await _index.UpsertAsync(new SearchDocumentBuilder(_schemas, "hubs", "company", "c1")
            .Display("bakery", "/c/bakery", "Werribee Bakery").Text("bread and condo-sized cakes").Term("suburb", "werribee")
            .Dates(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow).Build());

        await _index.UpsertAsync(new SearchDocumentBuilder(_schemas, "phil", "project", "secret")
            .Display("secret", "/projects/secret", "Unreleased Residences").Text("condominium unreleased").Restrict("staff")
            .Dates(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow).Build());
    }

    [Fact]
    public async Task Search_MatchesTextAndStaysInsideTheSite()
    {
        if (_index is null) return;
        await SeedAsync();

        var result = await _index.SearchAsync(new SearchRequest("phil") { Text = "condominium" });

        result.Items.Select(i => i.ItemId).Should().BeEquivalentTo(new[] { "glam", "g1" });
        result.Total.Should().Be(2);
    }

    [Fact]
    public async Task Search_HidesPrivateRowsUnlessTheCallerHoldsTheKey()
    {
        if (_index is null) return;
        await SeedAsync();

        var without = await _index.SearchAsync(new SearchRequest("phil") { Text = "unreleased" });
        var with = await _index.SearchAsync(new SearchRequest("phil") { Text = "unreleased", AccessKeys = new[] { "staff" } });

        without.Total.Should().Be(0);
        with.Items.Select(i => i.ItemId).Should().Equal("secret");
    }

    [Fact]
    public async Task Search_FiltersByTermAndNumberRange()
    {
        if (_index is null) return;
        await SeedAsync();

        var result = await _index.SearchAsync(new SearchRequest("phil")
        {
            ContentTypes = new[] { "project" },
            Terms = new[] { new TermFilter("developer", new[] { "smdc" }) },
            Ranges = new[] { new RangeFilter("priceMinPhp", 5_000_000m, 7_000_000m) },
        });

        result.Items.Select(i => i.ItemId).Should().Equal("glam");
    }

    [Fact]
    public async Task Search_FiltersByFlag()
    {
        if (_index is null) return;
        await SeedAsync();

        var result = await _index.SearchAsync(new SearchRequest("phil")
        {
            ContentTypes = new[] { "project" },
            Flags = new[] { new FlagFilter("rfo", true) },
        });

        result.Items.Select(i => i.ItemId).Should().Equal("jade");
    }

    [Fact]
    public async Task Search_OrdersByANumberAttribute()
    {
        if (_index is null) return;
        await SeedAsync();

        var result = await _index.SearchAsync(new SearchRequest("phil")
        {
            ContentTypes = new[] { "project" },
            OrderByNumber = new NumberSort("priceMinPhp", Descending: true),
        });

        result.Items.Select(i => i.ItemId).Should().Equal("jade", "glam");
    }

    [Fact]
    public async Task Search_FindsRowsNearAPoint()
    {
        if (_index is null) return;
        await SeedAsync();

        // The point is about 1 km from Glam and about 10 km from Jade.
        var near = await _index.SearchAsync(new SearchRequest("phil")
        {
            ContentTypes = new[] { "project" },
            Near = new GeoFilter(14.6500, 121.0300, 2_000),
        });

        near.Items.Select(i => i.ItemId).Should().Equal("glam");
    }

    [Fact]
    public async Task Upsert_ReplacesTheRowForTheSameItem()
    {
        if (_index is null) return;
        await SeedAsync();

        await _index.UpsertAsync(Project("glam", "Glam Residences Tower").Text("renamed").Build());

        var result = await _index.SearchAsync(new SearchRequest("phil") { ContentTypes = new[] { "project" }, Text = "renamed" });
        result.Items.Single().Title.Should().Be("Glam Residences Tower");
        (await _db!.Set<SearchDocument>().CountAsync(d => d.SiteKey == "phil" && d.ItemId == "glam")).Should().Be(1);
    }

    [Fact]
    public async Task Delete_RemovesTheItem()
    {
        if (_index is null) return;
        await SeedAsync();

        await _index.DeleteAsync("phil", "glam");

        (await _index.SearchAsync(new SearchRequest("phil") { Text = "pool" })).Total.Should().Be(0);
    }

    [Fact]
    public async Task Reindex_ReplacesOnlyThatSite()
    {
        if (_index is null) return;
        await SeedAsync();

        var written = await _index.ReindexSiteAsync("phil", OnlyJade());

        written.Should().Be(1);
        (await _index.SearchAsync(new SearchRequest("phil"))).Items.Select(i => i.ItemId).Should().Equal("jade");
        (await _index.SearchAsync(new SearchRequest("hubs"))).Total.Should().Be(1);

        async IAsyncEnumerable<SearchDocument> OnlyJade()
        {
            yield return Project("jade", "Jade Residences").Build();
            await Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Reindex_RefusesADocumentFromAnotherSite()
    {
        if (_index is null) return;

        var act = () => _index.ReindexSiteAsync("phil", Wrong());

        await act.Should().ThrowAsync<InvalidOperationException>();

        async IAsyncEnumerable<SearchDocument> Wrong()
        {
            yield return new SearchDocumentBuilder(_schemas, "hubs", "company", "x").Display("x", "/x", "X").Build();
            await Task.CompletedTask;
        }
    }
}

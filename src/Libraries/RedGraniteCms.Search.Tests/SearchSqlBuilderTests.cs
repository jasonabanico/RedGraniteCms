using FluentAssertions;
using Npgsql;
using Xunit;

namespace RedGraniteCms.Search.Tests;

public class SearchSqlBuilderTests
{
    private static readonly SearchSchemaRegistry Schemas = TestSchemas.Create();
    private static readonly SearchOptions Options = new();

    private static SearchSql Build(SearchRequest request) => SearchSqlBuilder.Build(request, Schemas, Options);

    private static object? ValueOf(SearchSql sql, string name) =>
        sql.CountParameters().Cast<NpgsqlParameter>().Single(p => p.ParameterName == name).Value;

    [Fact]
    public void AlwaysScopesToTheSiteAndPublicRows()
    {
        var sql = Build(new SearchRequest("phil"));

        sql.Select.Should().Contain("d.\"SiteKey\" = @p0");
        sql.Select.Should().Contain("d.\"Visibility\" = 'public'");
        ValueOf(sql, "p0").Should().Be("phil");
    }

    [Fact]
    public void PrivateRowsNeedAMatchingAccessKey()
    {
        var sql = Build(new SearchRequest("phil") { AccessKeys = new[] { "staff" } });

        sql.Select.Should().Contain("d.\"AccessKey\" = ANY(");
    }

    [Fact]
    public void TextSearchUsesTheConfiguredLanguageAndRanksWithBoost()
    {
        var sql = Build(new SearchRequest("phil") { Text = "condo near ortigas" });

        sql.Select.Should().Contain("websearch_to_tsquery('english'");
        sql.Select.Should().Contain("ts_rank(");
        sql.Select.Should().Contain("d.\"Boost\"");
    }

    [Fact]
    public void ValuesNeverAppearInTheSqlText()
    {
        var evil = "x'); DROP TABLE \"SearchDocuments\"; --";

        var sql = Build(new SearchRequest("phil")
        {
            Text = evil,
            ContentTypes = new[] { "project" },
            Terms = new[] { new TermFilter("district", new[] { evil }) },
        });

        sql.Select.Should().NotContain("DROP TABLE");
        sql.Select.Should().NotContain(evil);
    }

    [Fact]
    public void TermFilterUsesTheSlotForEachContentType()
    {
        var sql = Build(new SearchRequest("phil") { ContentTypes = new[] { "project" }, Terms = new[] { new TermFilter("district", new[] { "bgc" }) } });

        sql.Select.Should().Contain("d.\"Term2\" &&");
    }

    [Fact]
    public void ANameThatMapsToDifferentSlotsBecomesOneBranchPerContentType()
    {
        // "developer" exists on project (Term1) only; "tag" exists on the fallback (Term1).
        var sql = Build(new SearchRequest("phil") { Terms = new[] { new TermFilter("tag", new[] { "news" }) } });

        sql.Select.Should().Contain("d.\"ContentType\" <> ALL(");
        sql.Select.Should().Contain("d.\"Term1\" &&");
    }

    [Fact]
    public void AFilterOnAnAttributeNoSearchedTypeDeclaresMatchesNothing()
    {
        var sql = Build(new SearchRequest("phil") { ContentTypes = new[] { "guide" }, Ranges = new[] { new RangeFilter("priceMinPhp", 1, 2) } });

        sql.Select.Should().Contain("FALSE");
    }

    [Fact]
    public void RangeFilterHandlesOpenEnds()
    {
        var both = Build(new SearchRequest("phil") { ContentTypes = new[] { "project" }, Ranges = new[] { new RangeFilter("priceMinPhp", 5, 10) } });
        var minOnly = Build(new SearchRequest("phil") { ContentTypes = new[] { "project" }, Ranges = new[] { new RangeFilter("priceMinPhp", 5, null) } });
        var maxOnly = Build(new SearchRequest("phil") { ContentTypes = new[] { "project" }, Ranges = new[] { new RangeFilter("priceMinPhp", null, 10) } });

        both.Select.Should().Contain("d.\"Num1\" BETWEEN");
        minOnly.Select.Should().Contain("d.\"Num1\" >=");
        maxOnly.Select.Should().Contain("d.\"Num1\" <=");
    }

    [Fact]
    public void FilterOfTheWrongKindIsRefused()
    {
        var act = () => Build(new SearchRequest("phil") { ContentTypes = new[] { "project" }, Ranges = new[] { new RangeFilter("district", 1, 2) } });

        act.Should().Throw<SearchSchemaException>();
    }

    [Fact]
    public void NearAddsABoundingBoxAndAnExactDistanceCheck()
    {
        var sql = Build(new SearchRequest("phil") { Near = new GeoFilter(14.55, 121.05, 3000) });

        sql.Select.Should().Contain("d.\"Latitude\" BETWEEN");
        sql.Select.Should().Contain("d.\"Longitude\" BETWEEN");
        sql.Select.Should().Contain("asin(sqrt(");
    }

    [Fact]
    public void NearRefusesAZeroRadius()
    {
        var act = () => Build(new SearchRequest("phil") { Near = new GeoFilter(14.5, 121, 0) });

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SortByNumberNeedsOneSharedColumn()
    {
        var ok = Build(new SearchRequest("phil") { ContentTypes = new[] { "project" }, OrderByNumber = new NumberSort("priceMinPhp") });
        ok.Select.Should().Contain("ORDER BY d.\"Num1\" ASC NULLS LAST");

        var act = () => Build(new SearchRequest("phil") { OrderByNumber = new NumberSort("nope") });
        act.Should().Throw<SearchSchemaException>();
    }

    [Fact]
    public void TakeIsClampedAndSkipIsNotNegative()
    {
        var sql = Build(new SearchRequest("phil") { Take = 5000, Skip = -4 });

        sql.SelectParameters().Cast<NpgsqlParameter>().Single(p => p.ParameterName == "take").Value.Should().Be(Options.MaxTake);
        sql.SelectParameters().Cast<NpgsqlParameter>().Single(p => p.ParameterName == "skip").Value.Should().Be(0);
    }

    [Fact]
    public void ParametersAreFreshObjectsOnEachCall()
    {
        var sql = Build(new SearchRequest("phil"));

        sql.SelectParameters()[0].Should().NotBeSameAs(sql.SelectParameters()[0]);
    }

    [Fact]
    public void SlotIndexesCoverOnlyTheSlotsInUse()
    {
        var statements = SearchSlotIndexes.Statements(Schemas);

        statements.Should().Contain(s => s.Contains("\"Term2\"") && s.Contains("USING GIN"));
        statements.Should().Contain(s => s.Contains("\"Num1\"") && s.Contains("\"SiteKey\", \"ContentType\""));
        statements.Should().NotContain(s => s.Contains("\"Term9\""));
        statements.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void OptionsRejectAnUnsafeTextSearchConfig()
    {
        var act = () => new SearchOptions { TextSearchConfig = "english'; DROP" }.Validate();

        act.Should().Throw<InvalidOperationException>();
    }
}

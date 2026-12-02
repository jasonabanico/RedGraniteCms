using FluentAssertions;
using Xunit;

namespace RedGraniteCms.Search.Tests;

public class SearchDocumentBuilderTests
{
    private static SearchDocumentBuilder Project() =>
        new(TestSchemas.Create(), "phil", "project", "item-1");

    [Fact]
    public void Build_PlacesValuesInTheSlotsTheSchemaDeclares()
    {
        var published = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(10));

        var doc = Project()
            .Display("glam", "/projects/glam", "Glam Residences", "Quezon City tower")
            .Text("pool deck lounge")
            .Term("developer", "smdc")
            .Term("district", "south-triangle", "quezon-city")
            .Number("priceMinPhp", 6_356_960m)
            .Date("turnoverDate", new DateTimeOffset(2025, 2, 1, 0, 0, 0, TimeSpan.Zero))
            .Flag("rfo", false)
            .Dates(published, published)
            .Build();

        doc.Term1.Should().Equal("smdc");
        doc.Term2.Should().Equal("south-triangle", "quezon-city");
        doc.Num1.Should().Be(6_356_960m);
        doc.Date1.Should().Be(new DateTimeOffset(2025, 2, 1, 0, 0, 0, TimeSpan.Zero));
        doc.Flag1.Should().BeFalse();
        doc.PublishedAt.Offset.Should().Be(TimeSpan.Zero);
        doc.SiteKey.Should().Be("phil");
        doc.ContentType.Should().Be("project");
    }

    [Fact]
    public void Build_RefusesAnUndeclaredAttribute()
    {
        var act = () => Project().Display("g", "/g", "G").Term("distrcit", "x");

        act.Should().Throw<SearchSchemaException>().WithMessage("*not declared*");
    }

    [Fact]
    public void Build_RefusesAValueOfTheWrongKind()
    {
        var act = () => Project().Display("g", "/g", "G").Number("district", 1);

        act.Should().Throw<SearchSchemaException>().WithMessage("*not Number*");
    }

    [Fact]
    public void Term_DropsBlanksAndDuplicates()
    {
        var doc = Project().Display("g", "/g", "G").Term("district", "a", " ", "a", "b ").Build();

        doc.Term2.Should().Equal("a", "b");
    }

    [Fact]
    public void Term_WithNoUsableValuesStoresNull()
    {
        var doc = Project().Display("g", "/g", "G").Term("district", " ").Build();

        doc.Term2.Should().BeNull();
    }

    [Fact]
    public void Build_UsesTheFallbackSchemaForOtherTypes()
    {
        var doc = new SearchDocumentBuilder(TestSchemas.Create(), "phil", "wiki-entry", "w1")
            .Display("w", "/w", "W").Term("tag", "news").Build();

        doc.Term1.Should().Equal("news");
    }

    [Fact]
    public void Build_NeedsASchemaForTheType()
    {
        var act = () => new SearchDocumentBuilder(TestSchemas.Create(), "hubs", "blog-post", "b1");

        act.Should().Throw<SearchSchemaException>();
    }

    [Fact]
    public void Build_NeedsATitle()
    {
        var act = () => Project().Build();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Restrict_MarksTheRowPrivate()
    {
        var doc = Project().Display("g", "/g", "G").Restrict("staff").Build();

        doc.Visibility.Should().Be(SearchVisibility.Private);
        doc.AccessKey.Should().Be("staff");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void SlotAccessors_RejectOutOfRangeSlots(int slot)
    {
        var doc = new SearchDocument();

        var act = () => doc.SetTerm(slot, new[] { "x" });

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}

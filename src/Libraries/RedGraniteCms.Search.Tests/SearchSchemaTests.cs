using FluentAssertions;
using Xunit;

namespace RedGraniteCms.Search.Tests;

public class SearchSchemaTests
{
    [Fact]
    public void Resolve_ReturnsTheTypesOwnSchema()
    {
        var schema = TestSchemas.Create().Resolve("phil", "project");

        schema!.ContentType.Should().Be("project");
        schema.Get("district", SlotKind.Term).Column.Should().Be("Term2");
    }

    [Fact]
    public void Resolve_FallsBackToTheAnyTypeSchema()
    {
        var schema = TestSchemas.Create().Resolve("phil", "wiki-entry");

        schema!.ContentType.Should().Be(SearchTypeSchema.AnyType);
    }

    [Fact]
    public void Resolve_ReturnsNullWhenTheSiteHasNoFallback()
    {
        TestSchemas.Create().Resolve("hubs", "blog-post").Should().BeNull();
    }

    [Fact]
    public void SameNameCanUseDifferentSlotsOnDifferentTypes()
    {
        var registry = TestSchemas.Create();

        registry.Resolve("phil", "project")!.Get("developer", SlotKind.Term).Column.Should().Be("Term1");
        registry.Resolve("phil", "guide")!.Get("topic", SlotKind.Term).Column.Should().Be("Term1");
        registry.Resolve("phil", "guide")!.Get("country", SlotKind.Term).Column.Should().Be("Term2");
    }

    [Fact]
    public void Builder_RejectsASlotOutsideTheRange()
    {
        var act = () => SearchSchemaRegistry.Build().ForSite("s").ForType("t", t => t.Term(SearchLimits.TermSlots + 1, "x"));

        act.Should().Throw<SearchSchemaException>().WithMessage("*outside*");
    }

    [Fact]
    public void Builder_RejectsTwoAttributesInOneSlot()
    {
        var act = () => SearchSchemaRegistry.Build().ForSite("s").ForType("t", t => t.Number(1, "a").Number(1, "b"));

        act.Should().Throw<SearchSchemaException>().WithMessage("*used by*");
    }

    [Fact]
    public void Builder_AllowsTheSameSlotNumberForDifferentKinds()
    {
        var act = () => SearchSchemaRegistry.Build().ForSite("s").ForType("t", t => t.Term(1, "a").Number(1, "b").Date(1, "c").Flag(1, "d"));

        act.Should().NotThrow();
    }

    [Fact]
    public void Builder_RejectsADuplicateName()
    {
        var act = () => SearchSchemaRegistry.Build().ForSite("s").ForType("t", t => t.Term(1, "a").Term(2, "a"));

        act.Should().Throw<SearchSchemaException>().WithMessage("*twice*");
    }

    [Fact]
    public void Builder_RejectsADuplicateTypeForASite()
    {
        var act = () => SearchSchemaRegistry.Build().ForSite("s").ForType("t", _ => { }).ForType("t", _ => { });

        act.Should().Throw<SearchSchemaException>().WithMessage("*already declared*");
    }

    [Fact]
    public void Get_RejectsTheWrongKind()
    {
        var schema = TestSchemas.Create().Resolve("phil", "project")!;

        var act = () => schema.Get("district", SlotKind.Number);

        act.Should().Throw<SearchSchemaException>().WithMessage("*not Number*");
    }
}

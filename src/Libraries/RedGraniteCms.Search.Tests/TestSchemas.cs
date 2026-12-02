namespace RedGraniteCms.Search.Tests;

internal static class TestSchemas
{
    public static SearchSchemaRegistry Create() =>
        SearchSchemaRegistry.Build()
            .ForSite("phil")
                .ForType("project", t => t
                    .Term(1, "developer").Term(2, "district").Term(3, "status")
                    .Number(1, "priceMinPhp").Number(2, "areaMinM2")
                    .Date(1, "turnoverDate")
                    .Flag(1, "rfo"))
                .ForType("guide", t => t
                    .Term(1, "topic").Term(2, "country"))
                .ForAnyType(t => t.Term(1, "tag"))
                .Done()
            .ForSite("hubs")
                .ForType("company", t => t.Term(1, "suburb").Term(2, "category"))
                .Done()
            .Create();
}

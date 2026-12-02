using System.Text.Json.Nodes;

namespace RedGraniteCms.Search;

/// <summary>
/// Fills a <see cref="SearchDocument"/> by attribute name. A name the schema does not declare, or a value of the
/// wrong kind, throws, so a typo fails when the row is written and not when a buyer searches.
/// </summary>
public sealed class SearchDocumentBuilder
{
    private readonly SearchTypeSchema _schema;
    private readonly SearchDocument _doc;

    public SearchDocumentBuilder(SearchSchemaRegistry registry, string siteKey, string contentType, string itemId, string language = "en")
    {
        _schema = registry.Resolve(siteKey, contentType)
            ?? throw new SearchSchemaException($"No schema is declared for {siteKey}/{contentType}.");

        _doc = new SearchDocument
        {
            SiteKey = siteKey,
            ContentType = contentType,
            ItemId = itemId,
            Language = language,
        };
    }

    public SearchDocumentBuilder Display(string slug, string url, string title, string? summary = null, string? imageUrl = null)
    {
        _doc.Slug = slug;
        _doc.Url = url;
        _doc.Title = title;
        _doc.Summary = summary;
        _doc.ImageUrl = imageUrl;
        return this;
    }

    public SearchDocumentBuilder Text(string searchText) { _doc.SearchText = searchText; return this; }

    public SearchDocumentBuilder Dates(DateTimeOffset publishedAt, DateTimeOffset updatedAt)
    {
        _doc.PublishedAt = publishedAt.ToUniversalTime();
        _doc.UpdatedAt = updatedAt.ToUniversalTime();
        return this;
    }

    public SearchDocumentBuilder Place(double latitude, double longitude) { _doc.Latitude = latitude; _doc.Longitude = longitude; return this; }
    public SearchDocumentBuilder Boost(double boost) { _doc.Boost = boost; return this; }

    public SearchDocumentBuilder Restrict(string accessKey)
    {
        _doc.Visibility = SearchVisibility.Private;
        _doc.AccessKey = accessKey;
        return this;
    }

    public SearchDocumentBuilder Extra(string name, JsonNode? value) { _doc.Extras[name] = value; return this; }

    public SearchDocumentBuilder Term(string name, params string[] values)
    {
        var cleaned = values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.Ordinal).ToArray();
        _doc.SetTerm(_schema.Get(name, SlotKind.Term).Slot, cleaned.Length == 0 ? null : cleaned);
        return this;
    }

    public SearchDocumentBuilder Number(string name, decimal? value) { _doc.SetNumber(_schema.Get(name, SlotKind.Number).Slot, value); return this; }
    public SearchDocumentBuilder Date(string name, DateTimeOffset? value) { _doc.SetDate(_schema.Get(name, SlotKind.Date).Slot, value?.ToUniversalTime()); return this; }
    public SearchDocumentBuilder Flag(string name, bool? value) { _doc.SetFlag(_schema.Get(name, SlotKind.Flag).Slot, value); return this; }

    public SearchDocument Build()
    {
        if (string.IsNullOrWhiteSpace(_doc.Title))
            throw new InvalidOperationException("A search document needs a title. Call Display first.");
        return _doc;
    }
}

/// <summary>Turns a source object (an Item, a project) into a search row, or null to leave it out of the index.</summary>
public interface ISearchMapper<in TSource>
{
    SearchDocument? Map(TSource source, SearchSchemaRegistry schemas);
}

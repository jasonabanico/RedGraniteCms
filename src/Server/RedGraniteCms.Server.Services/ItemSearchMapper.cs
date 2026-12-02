using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using RedGraniteCms.Search;
using RedGraniteCms.Server.Core.Interfaces;
using RedGraniteCms.Server.Core.Models;

namespace RedGraniteCms.Server.Services;

/// <summary>
/// The default Item to search row mapping. Only published, public Items are indexed. The URL is
/// "/{contentType}/{slug}"; a site that routes differently supplies its own mapper.
/// The site's schema needs a "tag" term attribute (or an any-type schema that declares it) for tags to be searchable.
/// </summary>
public sealed class ItemSearchMapper : ISearchMapper<Item>
{
    private static readonly Regex Markup = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Spaces = new("\\s+", RegexOptions.Compiled);

    private readonly string _siteKey;

    public ItemSearchMapper(string siteKey) => _siteKey = siteKey;

    public SearchDocument? Map(Item item, SearchSchemaRegistry schemas)
    {
        if (item.Status != ItemStatus.Published || item.Visibility != ItemVisibility.Public)
            return null;

        var schema = schemas.Resolve(_siteKey, item.ContentType);
        if (schema is null)
            return null; // the site has not declared this content type, so it is not searchable

        var slug = item.Slug ?? item.Id.ToString("N");
        var builder = new SearchDocumentBuilder(schemas, _siteKey, item.ContentType, item.Id.ToString(), item.Language)
            .Display(slug, $"/{item.ContentType}/{slug}", item.Title, item.Summary, ImageOf(item))
            .Text(PlainText(item))
            .Dates(item.PublishedAt ?? item.CreatedAt, item.LastModifiedAt);

        if (schema.TryGet("tag", out var tag) && tag.Kind == SlotKind.Term && item.Tags.Count > 0)
            builder.Term("tag", item.Tags.ToArray());

        return builder.Build();
    }

    internal static string PlainText(Item item)
    {
        var parts = new[] { item.Summary, item.Content, string.Join(' ', item.Tags) };
        var text = Markup.Replace(string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p))), " ");
        return Spaces.Replace(text, " ").Trim();
    }

    private static string? ImageOf(Item item)
    {
        if (item.Metadata.TryGetPropertyValue("og", out var og) && og is JsonObject ogObject
            && ogObject.TryGetPropertyValue("image", out var image) && TextOf(image) is { Length: > 0 } ogImage)
            return ogImage;

        return item.Metadata.TryGetPropertyValue("hero_image_url", out var hero) ? TextOf(hero) : null;
    }

    private static string? TextOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}

/// <summary>Writes Items to the search index. A failure here is logged and does not fail the content change.</summary>
public sealed class ItemSearchSync : IItemSearchSync
{
    private readonly ISearchIndex _index;
    private readonly ItemSearchMapper _mapper;
    private readonly SearchSchemaRegistry _schemas;
    private readonly string _siteKey;
    private readonly ILogger<ItemSearchSync> _logger;

    public ItemSearchSync(ISearchIndex index, ItemSearchMapper mapper, SearchSchemaRegistry schemas, ItemSearchOptions options, ILogger<ItemSearchSync> logger)
    {
        _index = index;
        _mapper = mapper;
        _schemas = schemas;
        _siteKey = options.SiteKey;
        _logger = logger;
    }

    public async Task SyncAsync(Item item, CancellationToken cancellationToken = default)
    {
        try
        {
            var id = item.Id.ToString();
            await _index.DeleteAsync(_siteKey, id, language: null, cancellationToken);

            var document = _mapper.Map(item, _schemas);
            if (document is not null)
                await _index.UpsertAsync(document, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Search index sync failed for item {ItemId}", item.Id);
        }
    }

    public async Task RemoveAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        try
        {
            await _index.DeleteAsync(_siteKey, itemId.ToString(), language: null, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Search index removal failed for item {ItemId}", itemId);
        }
    }
}

public sealed class ItemSearchOptions
{
    /// <summary>The site key used for every Item this host indexes.</summary>
    public string SiteKey { get; set; } = "default";
}

namespace RedGraniteCms.Search;

public interface ISearchIndex
{
    /// <summary>Writes one row, replacing any row with the same site, item and language.</summary>
    Task UpsertAsync(SearchDocument document, CancellationToken cancellationToken = default);

    /// <summary>Removes the rows for an item, in one language or in all of them.</summary>
    Task DeleteAsync(string siteKey, string itemId, string? language = null, CancellationToken cancellationToken = default);

    Task<SearchResult> SearchAsync(SearchRequest request, CancellationToken cancellationToken = default);

    /// <summary>Replaces every row for a site with the supplied documents, in one transaction.</summary>
    Task<int> ReindexSiteAsync(string siteKey, IAsyncEnumerable<SearchDocument> documents, CancellationToken cancellationToken = default);
}

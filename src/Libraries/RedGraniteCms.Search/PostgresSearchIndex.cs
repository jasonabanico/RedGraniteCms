using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace RedGraniteCms.Search;

public sealed class PostgresSearchIndex<TContext> : ISearchIndex where TContext : DbContext
{
    private const int BatchSize = 200;

    private readonly TContext _db;
    private readonly SearchSchemaRegistry _schemas;
    private readonly SearchOptions _options;

    public PostgresSearchIndex(TContext db, SearchSchemaRegistry schemas, IOptions<SearchOptions> options)
    {
        _db = db;
        _schemas = schemas;
        _options = options.Value;
    }

    public async Task UpsertAsync(SearchDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await DeleteRowsAsync(document.SiteKey, document.ItemId, document.Language, cancellationToken);

        _db.Set<SearchDocument>().Add(document);
        await _db.SaveChangesAsync(cancellationToken);
        _db.Entry(document).State = EntityState.Detached;

        await tx.CommitAsync(cancellationToken);
    }

    public Task DeleteAsync(string siteKey, string itemId, string? language = null, CancellationToken cancellationToken = default) =>
        DeleteRowsAsync(siteKey, itemId, language, cancellationToken);

    private Task<int> DeleteRowsAsync(string siteKey, string itemId, string? language, CancellationToken cancellationToken)
    {
        var rows = _db.Set<SearchDocument>().Where(d => d.SiteKey == siteKey && d.ItemId == itemId);
        if (language is not null)
            rows = rows.Where(d => d.Language == language);
        return rows.ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<SearchResult> SearchAsync(SearchRequest request, CancellationToken cancellationToken = default)
    {
        var sql = SearchSqlBuilder.Build(request, _schemas, _options);

        var total = await _db.Database
            .SqlQueryRaw<int>(sql.Count, sql.CountParameters())
            .SingleAsync(cancellationToken);

        if (total == 0)
            return new SearchResult(Array.Empty<SearchDocument>(), 0);

        var items = await _db.Set<SearchDocument>()
            .FromSqlRaw(sql.Select, sql.SelectParameters())
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return new SearchResult(items, total);
    }

    public async Task<int> ReindexSiteAsync(string siteKey, IAsyncEnumerable<SearchDocument> documents, CancellationToken cancellationToken = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.Set<SearchDocument>().Where(d => d.SiteKey == siteKey).ExecuteDeleteAsync(cancellationToken);

        var written = 0;
        var batch = new List<SearchDocument>(BatchSize);

        async Task FlushAsync()
        {
            if (batch.Count == 0) return;
            _db.Set<SearchDocument>().AddRange(batch);
            await _db.SaveChangesAsync(cancellationToken);
            foreach (var d in batch) _db.Entry(d).State = EntityState.Detached;
            written += batch.Count;
            batch.Clear();
        }

        await foreach (var doc in documents.WithCancellation(cancellationToken))
        {
            if (doc.SiteKey != siteKey)
                throw new InvalidOperationException($"Document {doc.ItemId} belongs to site '{doc.SiteKey}', not '{siteKey}'.");

            batch.Add(doc);
            if (batch.Count >= BatchSize)
                await FlushAsync();
        }

        await FlushAsync();
        await tx.CommitAsync(cancellationToken);
        return written;
    }
}

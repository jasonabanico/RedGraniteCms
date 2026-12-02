using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RedGraniteCms.Search;

/// <summary>
/// Indexes for the slots a schema actually uses. Unused slots get none, so they cost nothing to write.
/// The statements are idempotent and contain only names built from slot numbers.
/// </summary>
public static class SearchSlotIndexes
{
    public static IReadOnlyList<string> Statements(SearchSchemaRegistry schemas)
    {
        var used = schemas.All
            .SelectMany(s => s.Attributes)
            .Select(a => (a.Kind, a.Slot, a.Column))
            .Distinct()
            .OrderBy(x => x.Kind).ThenBy(x => x.Slot);

        var sql = new List<string>();
        foreach (var (kind, slot, column) in used)
        {
            var name = $"IX_{SearchSqlBuilder.Table}_{column}";
            sql.Add(kind == SlotKind.Term
                ? $"CREATE INDEX IF NOT EXISTS \"{name}\" ON \"{SearchSqlBuilder.Table}\" USING GIN (\"{column}\") WHERE \"{column}\" IS NOT NULL"
                : $"CREATE INDEX IF NOT EXISTS \"{name}\" ON \"{SearchSqlBuilder.Table}\" (\"SiteKey\", \"ContentType\", \"{column}\") WHERE \"{column}\" IS NOT NULL");
        }

        return sql;
    }
}

/// <summary>Creates the slot indexes at startup. Logs and carries on if the table does not exist yet.</summary>
public sealed class SearchSlotIndexInitializer<TContext> : IHostedService where TContext : DbContext
{
    private readonly IServiceScopeFactory _scopes;
    private readonly SearchSchemaRegistry _schemas;
    private readonly ILogger<SearchSlotIndexInitializer<TContext>> _logger;

    public SearchSlotIndexInitializer(IServiceScopeFactory scopes, SearchSchemaRegistry schemas, ILogger<SearchSlotIndexInitializer<TContext>> logger)
    {
        _scopes = scopes;
        _schemas = schemas;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TContext>();
            foreach (var statement in SearchSlotIndexes.Statements(_schemas))
                await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Search slot indexes were not created. Apply migrations, then restart.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

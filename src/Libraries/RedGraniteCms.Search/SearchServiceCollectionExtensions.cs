using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace RedGraniteCms.Search;

public static class SearchServiceCollectionExtensions
{
    /// <summary>Registers the PostgreSQL search index over the host's DbContext, with the sites' schemas.</summary>
    public static IServiceCollection AddSearch<TContext>(
        this IServiceCollection services,
        Action<SearchSchemaBuilder> declareSchemas,
        Action<SearchOptions>? configure = null)
        where TContext : DbContext
    {
        var builder = SearchSchemaRegistry.Build();
        declareSchemas(builder);

        var options = new SearchOptions();
        configure?.Invoke(options);
        options.Validate();

        services.AddSingleton(builder.Create());
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(options));
        services.AddScoped<ISearchIndex, PostgresSearchIndex<TContext>>();
        services.AddHostedService<SearchSlotIndexInitializer<TContext>>();
        return services;
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace RedGraniteCms.Ledger;

public static class LedgerServiceCollectionExtensions
{
    /// <summary>Registers the ledger over the host's DbContext and the Kinds the site accepts.</summary>
    public static IServiceCollection AddLedger<TContext>(this IServiceCollection services, Action<LedgerKindRegistry> registerKinds)
        where TContext : DbContext
    {
        var registry = new LedgerKindRegistry();
        registerKinds(registry);

        services.AddSingleton(registry);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ILedger, LedgerService<TContext>>();
        services.AddHostedService<LedgerRetentionService>();
        return services;
    }
}

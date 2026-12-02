using Microsoft.Extensions.DependencyInjection;
using RedGraniteCms.Server.Core.Interfaces;

namespace RedGraniteCms.Server.Services;

public static class ServiceExtensions
{
    public static void AddServices(this IServiceCollection service)
    {
        service.AddScoped<IItemService, ItemService>();
    }

    /// <summary>Keeps the search index in step with Items under one site key. Declare the site's schema in AddSearch.</summary>
    public static void AddItemSearch(this IServiceCollection service, string siteKey)
    {
        service.AddSingleton(new ItemSearchOptions { SiteKey = siteKey });
        service.AddSingleton(new ItemSearchMapper(siteKey));
        service.AddScoped<IItemSearchSync, ItemSearchSync>();
    }
}

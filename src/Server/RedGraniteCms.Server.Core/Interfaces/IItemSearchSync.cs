using RedGraniteCms.Server.Core.Models;

namespace RedGraniteCms.Server.Core.Interfaces;

/// <summary>Keeps the search index in step with Items. Called after an Item is added, updated or deleted.</summary>
public interface IItemSearchSync
{
    Task SyncAsync(Item item, CancellationToken cancellationToken = default);
    Task RemoveAsync(Guid itemId, CancellationToken cancellationToken = default);
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RedGraniteCms.Ledger;

/// <summary>Deletes expired ledger entries once a day, so personal data does not outlive its retention date.</summary>
public sealed class LedgerRetentionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<LedgerRetentionService> _logger;
    private readonly TimeSpan _interval;

    public LedgerRetentionService(IServiceScopeFactory scopes, ILogger<LedgerRetentionService> logger, TimeSpan? interval = null)
    {
        _scopes = scopes;
        _logger = logger;
        _interval = interval ?? TimeSpan.FromHours(24);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var ledger = scope.ServiceProvider.GetRequiredService<ILedger>();
                var deleted = await ledger.PurgeExpiredAsync(stoppingToken);
                if (deleted > 0)
                    _logger.LogInformation("Ledger retention deleted {Count} expired entries", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ledger retention run failed");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try { return await timer.WaitForNextTickAsync(token); }
        catch (OperationCanceledException) { return false; }
    }
}

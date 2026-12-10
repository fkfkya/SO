using DressTrack.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Domain;

public sealed class StorageExpiry(AppDbContext db, ParcelTransitions transitions, TimeProvider clock)
{
    public async Task<int> ReturnOverdueAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var overdueIds = await db.Parcels.AsNoTracking()
            .Where(p => p.Status == ParcelStatus.AwaitingPickup && p.StorageDeadline <= now)
            .Select(p => p.Id)
            .ToListAsync(ct);

        var returned = 0;
        foreach (var parcelId in overdueIds)
        {
            if (await transitions.TryApplyAsync(Transition.ExpireStorage(parcelId, now), ct))
            {
                returned++;
            }
        }
        return returned;
    }
}

public sealed class StorageExpiryWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<StorageExpiryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = configuration.GetValue("StorageExpiry:Interval", DefaultInterval);
        using var timer = new PeriodicTimer(interval, clock);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var expiry = scope.ServiceProvider.GetRequiredService<StorageExpiry>();
            var returned = await expiry.ReturnOverdueAsync(ct);
            if (returned > 0)
            {
                logger.LogInformation("Storage expiry returned {Count} parcels", returned);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Storage expiry run failed");
        }
    }
}

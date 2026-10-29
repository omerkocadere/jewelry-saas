using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Domain.InventoryStocks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Periodically sweeps open QR-scan inventory sessions and auto-cancels any session
/// that has been idle longer than <see cref="StaleThreshold"/>. This protects the
/// "one open QR scan per store" invariant from being permanently blocked when the
/// initiating client crashes, loses connectivity, or simply walks away.
/// </summary>
/// <remarks>
/// Runs as a singleton <see cref="BackgroundService"/> on a 10-minute tick. Each sweep
/// acquires a scoped <see cref="IApplicationDbContext"/> from a platform child scope
/// (<see cref="IDataScopeRunner"/>) because <c>DbContext</c> is registered as Scoped and cannot be resolved from a
/// singleton.
/// <para>
/// The tenant global query filter is bypassed via <see cref="EntityFrameworkQueryableExtensions.IgnoreQueryFilters{T}(IQueryable{T})"/>
/// — there is no current-user context on the background thread, so without bypassing the
/// filter no rows would ever be returned.
/// </para>
/// <para>
/// Failures are caught and logged per sweep so a transient DB hiccup never tears down the host.
/// </para>
/// </remarks>
public sealed class QrScanAutoCancelService : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan StaleThreshold = TimeSpan.FromHours(1);

    private readonly IDataScopeRunner _scopes;
    private readonly ILogger<QrScanAutoCancelService> _logger;
    private readonly IQrScanEventBus _eventBus;

    public QrScanAutoCancelService(
        IDataScopeRunner scopes,
        ILogger<QrScanAutoCancelService> logger,
        IQrScanEventBus eventBus
    )
    {
        _scopes = scopes;
        _logger = logger;
        _eventBus = eventBus;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Run an initial sweep on startup so stale sessions from a prior process are cleaned up
        // immediately instead of waiting one full interval.
        await SweepAsync(stoppingToken);

        using var timer = new PeriodicTimer(SweepInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await SweepAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown — host is stopping.
        }
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _scopes.InPlatformAsync(services => CancelStaleScansAsync(services, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // Shutdown in progress — bubble up to ExecuteAsync.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "QrScanAutoCancelService sweep failed; will retry on next tick.");
        }
    }

    private async Task CancelStaleScansAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var dbContext = services.GetRequiredService<IApplicationDbContext>();

        // InventoryStock.Created is DateTimeOffset (BaseAuditableEntity), so compare in UTC.
        var cutoff = DateTimeOffset.UtcNow - StaleThreshold;

        // IgnoreQueryFilters: this hosted service has no current-user / tenant context,
        // so the global tenant filter would otherwise hide every row. Soft-delete filter
        // on related entities is irrelevant here — InventoryStock is not soft-deletable.
        var staleScans = await dbContext
            .InventoryStocks.IgnoreQueryFilters()
            .Where(s =>
                s.ScanType == InventoryScanType.QrCode && s.Status == InventoryStockStatus.Open && s.Created < cutoff
            )
            .ToListAsync(cancellationToken);

        if (staleScans.Count == 0)
            return;

        var now = DateTimeOffset.UtcNow;
        foreach (var scan in staleScans)
        {
            scan.Status = InventoryStockStatus.Canceled;
            scan.ClosedAt = now;
            scan.AutoCanceled = true;
            scan.CanceledReason = CancelReason.Timeout;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // Notify any connected SSE clients so their streams terminate cleanly.
        var canceledEvent = new QrScanBusEvent(
            SseEventTypes.StatusChanged,
            JsonSerializer.Serialize(new { status = "Canceled" }, JsonSerializerOptions.Web)
        );
        var canceledIds = staleScans.Select(s => s.Id).ToList();
        foreach (var id in canceledIds)
        {
            _eventBus.Publish(id, canceledEvent);
            _eventBus.Close(id);
        }

        _logger.LogInformation(
            "QrScanAutoCancelService: auto-canceled {Count} stale QR scan(s) (idle > {Hours}h).",
            staleScans.Count,
            StaleThreshold.TotalHours
        );
    }
}

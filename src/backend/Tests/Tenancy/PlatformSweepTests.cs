using System.Diagnostics.Metrics;
using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.Telemetry;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// The sweeps that look after every tenant at once — expired credits, renders nobody will deliver, QR scans left open, the
/// platform's business gauges — run in the platform scope and read every tenant's rows by saying so, with <c>AcrossTenants()</c>: each reaches two
/// tenants' rows here.
/// </summary>
/// <remarks>
/// The tenant filter answers a platform scope with no tenant's rows, so a sweep that forgot to say
/// <c>AcrossTenants()</c> finds nothing and its test goes red. The container is shared, so a sweep may reach rows of
/// other tests' tenants too: each test asserts on its own two.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class PlatformSweepTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The tenants this test stocked: their shelves are cleared after it, the container being
    /// shared.</summary>
    private readonly List<int> _stocked = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => TenantSeed.ClearShelvesAsync(fixture, [.. _stocked]);

    [RequiresDockerFact]
    public async Task Credit_expiry_sweeps_every_tenant()
    {
        await using var services = Services();
        var lots = new[] { await ExpiredLotAsync(), await ExpiredLotAsync() };

        await ActivatorUtilities.CreateInstance<CreditExpirySweeper>(services).SweepAsync(CancellationToken.None);

        foreach (var (tenant, lot) in lots)
        {
            await using var read = fixture.CreateContext(DataScope.Tenant(tenant));
            Assert.Equal(
                CreditLotStatus.Expired,
                (await read.CreditLots.AsNoTracking().SingleAsync(l => l.Id == lot)).Status
            );
            var forfeited = await read.CreditTransactions.AsNoTracking().SingleAsync(t => t.LotId == lot);
            Assert.Equal((CreditTransactionType.Expiry, -4m), (forfeited.Type, forfeited.Amount));
        }
    }

    [RequiresDockerFact]
    public async Task Stranded_renders_of_every_tenant_are_delivered_again()
    {
        var queue = new RecordingQueue();
        await using var services = Services(s => s.AddSingleton<IAiStudioJobQueue>(queue));
        var stranded = new[] { await StrandedJobAsync(), await StrandedJobAsync() };

        await ActivatorUtilities.CreateInstance<AiStudioJobSweeper>(services).SweepAsync(CancellationToken.None);

        Assert.Superset(stranded.ToHashSet(), queue.Redelivered.ToHashSet());
    }

    [RequiresDockerFact]
    public async Task Stale_qr_scans_of_every_tenant_are_cancelled()
    {
        var bus = new RecordingScanBus();
        await using var services = Services(s => s.AddSingleton<IQrScanEventBus>(bus));
        var scans = new[] { await StaleScanAsync(), await StaleScanAsync() };

        await ActivatorUtilities.CreateInstance<QrScanAutoCancelService>(services).SweepAsync(CancellationToken.None);

        foreach (var (tenant, scan) in scans)
        {
            await using var read = fixture.CreateContext(DataScope.Tenant(tenant));
            var cancelled = await read.InventoryStocks.AsNoTracking().SingleAsync(s => s.Id == scan);
            Assert.Equal(
                (InventoryStockStatus.Canceled, true, CancelReason.Timeout),
                (cancelled.Status, cancelled.AutoCanceled, cancelled.CanceledReason)
            );
            Assert.Contains(scan, bus.Closed);
        }
    }

    /// <summary>The gauge of active pieces counts every tenant's: two tenants' pieces at least, here.</summary>
    [RequiresDockerFact]
    public async Task Business_metrics_count_every_tenant()
    {
        await using var services = Services(s => s.AddOptions<SubscriptionOptions>());
        foreach (var tenant in new[] { await TenantSeed.TenantAsync(fixture), await TenantSeed.TenantAsync(fixture) })
            await ActivePieceAsync(tenant);

        await ActivatorUtilities.CreateInstance<BusinessMetricsService>(services).RefreshAsync(CancellationToken.None);

        Assert.True(ActivePiecesGauge() >= 2, $"the gauge read {ActivePiecesGauge()}");
    }

    private ServiceProvider Services(Action<IServiceCollection>? more = null) =>
        FixtureServices.Create(
            fixture,
            services =>
            {
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now));
                more?.Invoke(services);
            }
        );

    /// <summary>A tenant of its own holding a lot of 4 credits that lapsed yesterday.</summary>
    private async Task<(int Tenant, int Lot)> ExpiredLotAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        var lot = CreditLot.Create(
            tenant,
            4m,
            Now.AddDays(-40),
            Now.AddDays(-1),
            CreditSource.Purchase,
            new CreditLotSnapshot("Paket", 1m)
        );
        db.CreditLots.Add(lot);
        await db.SaveChangesAsync();
        return (tenant, lot.Id);
    }

    /// <summary>A render of a tenant of its own, queued an hour ago and never picked up.</summary>
    private async Task<int> StrandedJobAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        var job = new AiStudioJob
        {
            Status = AiStudioJobStatus.Queued,
            SourceImageKey = "sources/stranded.webp",
            CreativeDirectionKey = "auto",
            VariationCount = 1,
            Created = Now.AddHours(-1),
        };
        db.AiStudioJobs.Add(job);
        await db.SaveChangesAsync();
        return job.Id;
    }

    /// <summary>A QR scan in a store of a tenant of its own, opened two hours ago and left.</summary>
    /// <remarks>The sweep reads the clock itself, not the container's, so the scan is dated off the real one.</remarks>
    private async Task<(int Tenant, int Scan)> StaleScanAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _stocked.Add(tenant);
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        var store = new Store { Name = "Vitrin" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();
        var scan = new InventoryStock
        {
            StoreId = store.Id,
            StoreName = store.Name,
            ScanType = InventoryScanType.QrCode,
            Status = InventoryStockStatus.Open,
            Created = DateTimeOffset.UtcNow.AddHours(-2),
        };
        db.InventoryStocks.Add(scan);
        await db.SaveChangesAsync();
        return (tenant, scan.Id);
    }

    private async Task ActivePieceAsync(int tenant)
    {
        _stocked.Add(tenant);
        var piece = (await TenantSeed.ProductsAsync(fixture, tenant, 1))[0];
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        (await db.Products.SingleAsync(p => p.Id == piece)).State = ProductState.Active;
        await db.SaveChangesAsync();
    }

    /// <summary>What <c>kuyumsmart.products.active</c> reads now: the most any of its gauges reports.</summary>
    private static int ActivePiecesGauge()
    {
        var seen = new List<int>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meters) =>
        {
            if (instrument.Meter == KuyumSmartTelemetry.Meter && instrument.Name == "kuyumsmart.products.active")
                meters.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<int>((_, value, _, _) => seen.Add(value));
        listener.Start();
        listener.RecordObservableInstruments();
        return seen.DefaultIfEmpty(0).Max();
    }

    private sealed class RecordingQueue : IAiStudioJobQueue
    {
        public List<int> Redelivered { get; } = [];

        public void Enqueue(int jobId) => throw new NotSupportedException();

        public void EnqueueRedelivery(int jobId) => Redelivered.Add(jobId);
    }

    private sealed class RecordingScanBus : IQrScanEventBus
    {
        public List<int> Closed { get; } = [];

        public ChannelReader<QrScanBusEvent> Subscribe(int scanId) => throw new NotSupportedException();

        public void Unsubscribe(int scanId, ChannelReader<QrScanBusEvent> reader) => throw new NotSupportedException();

        public void Publish(int scanId, QrScanBusEvent @event) { }

        public void Close(int scanId) => Closed.Add(scanId);
    }
}

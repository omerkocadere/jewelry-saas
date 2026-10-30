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
/// The sweeps that look after every shop at once — expired credits, renders nobody will deliver, QR scans left open, the
/// platform's business gauges — run in the platform scope and read every shop's rows by saying so, with <c>AcrossShops()</c>: each reaches two
/// shops' rows here.
/// </summary>
/// <remarks>
/// Under the tenant filter as it stands a platform scope still reads every shop, so these pass whether or not a sweep
/// says so; once the filter answers a platform scope with nothing, a sweep that leans on the old reading finds no rows.
/// The container is shared, so a sweep may reach rows of other tests' shops too: each test asserts on its own two.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class PlatformSweepTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The shops this test stocked: their shelves are cleared after it, the container being shared.</summary>
    private readonly List<int> _stocked = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => ShopSeed.ClearShelvesAsync(fixture, [.. _stocked]);

    [RequiresDockerFact]
    public async Task Credit_expiry_sweeps_every_shop()
    {
        await using var services = Services();
        var lots = new[] { await ExpiredLotAsync(), await ExpiredLotAsync() };

        await ActivatorUtilities.CreateInstance<CreditExpirySweeper>(services).SweepAsync(CancellationToken.None);

        foreach (var (shop, lot) in lots)
        {
            await using var read = fixture.CreateContext(DataScope.Shop(shop));
            Assert.Equal(
                CreditLotStatus.Expired,
                (await read.CreditLots.AsNoTracking().SingleAsync(l => l.Id == lot)).Status
            );
            var forfeited = await read.CreditTransactions.AsNoTracking().SingleAsync(t => t.LotId == lot);
            Assert.Equal((CreditTransactionType.Expiry, -4m), (forfeited.Type, forfeited.Amount));
        }
    }

    [RequiresDockerFact]
    public async Task Stranded_renders_of_every_shop_are_delivered_again()
    {
        var queue = new RecordingQueue();
        await using var services = Services(s => s.AddSingleton<IAiStudioJobQueue>(queue));
        var stranded = new[] { await StrandedJobAsync(), await StrandedJobAsync() };

        await ActivatorUtilities.CreateInstance<AiStudioJobSweeper>(services).SweepAsync(CancellationToken.None);

        Assert.Superset(stranded.ToHashSet(), queue.Redelivered.ToHashSet());
    }

    [RequiresDockerFact]
    public async Task Stale_qr_scans_of_every_shop_are_cancelled()
    {
        var bus = new RecordingScanBus();
        await using var services = Services(s => s.AddSingleton<IQrScanEventBus>(bus));
        var scans = new[] { await StaleScanAsync(), await StaleScanAsync() };

        await ActivatorUtilities.CreateInstance<QrScanAutoCancelService>(services).SweepAsync(CancellationToken.None);

        foreach (var (shop, scan) in scans)
        {
            await using var read = fixture.CreateContext(DataScope.Shop(shop));
            var cancelled = await read.InventoryStocks.AsNoTracking().SingleAsync(s => s.Id == scan);
            Assert.Equal(
                (InventoryStockStatus.Canceled, true, CancelReason.Timeout),
                (cancelled.Status, cancelled.AutoCanceled, cancelled.CanceledReason)
            );
            Assert.Contains(scan, bus.Closed);
        }
    }

    /// <summary>The gauge of active pieces counts every shop's: two shops' pieces at least, here.</summary>
    [RequiresDockerFact]
    public async Task Business_metrics_count_every_shop()
    {
        await using var services = Services(s => s.AddOptions<SubscriptionOptions>());
        foreach (var shop in new[] { await ShopSeed.ShopAsync(fixture), await ShopSeed.ShopAsync(fixture) })
            await ActivePieceAsync(shop);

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

    /// <summary>A shop of its own holding a lot of 4 credits that lapsed yesterday.</summary>
    private async Task<(int Shop, int Lot)> ExpiredLotAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        var lot = CreditLot.Create(
            shop,
            4m,
            Now.AddDays(-40),
            Now.AddDays(-1),
            CreditSource.Purchase,
            new CreditLotSnapshot("Paket", 1m)
        );
        db.CreditLots.Add(lot);
        await db.SaveChangesAsync();
        return (shop, lot.Id);
    }

    /// <summary>A render of a shop of its own, queued an hour ago and never picked up.</summary>
    private async Task<int> StrandedJobAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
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

    /// <summary>A QR scan in a store of a shop of its own, opened two hours ago and left.</summary>
    /// <remarks>The sweep reads the clock itself, not the container's, so the scan is dated off the real one.</remarks>
    private async Task<(int Shop, int Scan)> StaleScanAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        _stocked.Add(shop);
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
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
        return (shop, scan.Id);
    }

    private async Task ActivePieceAsync(int shop)
    {
        _stocked.Add(shop);
        var piece = (await ShopSeed.ProductsAsync(fixture, shop, 1))[0];
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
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

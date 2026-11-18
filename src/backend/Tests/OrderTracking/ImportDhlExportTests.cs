using System.Globalization;
using ClosedXML.Excel;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.ImportDhlExport;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Services.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// DHL's shipment export uploaded against a real database: each parcel ties itself to its order by the first rule that
/// fits — already tied, the same tracking number, the ikas order number, exactly one WhatsApp order (open, or shipped by hand without a number) — or waits for a
/// person; rows on or before the cutoff touch nothing; the same file twice ties nothing twice; another tenant's orders are
/// never reached. Every name, number and reference here is invented.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ImportDhlExportTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The test sites' cutoff: a row shipped on 15 October or before is not processed.</summary>
    private static readonly DateOnly Cutoff = new(2026, 10, 15);

    private static readonly DateOnly ShipDay = new(2026, 10, 28);

    /// <summary>A row of DHL's report, as the panel reads it.</summary>
    private sealed record Row(
        string Number,
        DateOnly ShippedOn,
        string? Reference,
        string Name,
        string City,
        decimal Amount,
        string Sentence = "Alıcı Adresine Yönlendirildi",
        string ShortWord = "Kuryede",
        DateOnly? DeliveredOn = null,
        DateOnly? ReturnStartedOn = null,
        DateOnly? ReturnedOn = null
    );

    private static readonly string[] Headers =
    [
        "GONDERI TARIHI",
        "GONDERI NO",
        "REFERANS NO",
        "ALICI ADI",
        "VARIS IL",
        "KAPIDA TAHSILAT BEDELI",
        "IADE DONUS TARIHI",
        "IADE TESLIM TARIHI",
        "TESLIM TARIHI",
        "GONDERI DURUM ACIKLAMA",
        "GONDERI KISA ACIKLAMA",
        "GONDERI VERI KAYNAGI",
    ];

    private static string Day(DateOnly? day) => day?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "-";

    /// <summary>DHL's layout — a title, the header row, then the rows — with days as text, as DHL's .xls holds them.</summary>
    private static MemoryStream Report(params Row[] rows)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Sheet1");
        sheet.Cell(1, 1).Value = "1.10.2026 ile 2.11.2026 Arası Gönderi Takip Raporu";
        for (var c = 0; c < Headers.Length; c++)
            sheet.Cell(2, c + 1).Value = Headers[c];

        for (var r = 0; r < rows.Length; r++)
        {
            var row = rows[r];
            string[] cells =
            [
                Day(row.ShippedOn),
                row.Number,
                row.Reference ?? string.Empty,
                row.Name,
                row.City,
                row.Amount.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ','),
                Day(row.ReturnStartedOn),
                Day(row.ReturnedOn),
                Day(row.DeliveredOn),
                row.Sentence,
                row.ShortWord,
                "SUBE.NET",
            ];
            for (var c = 0; c < cells.Length; c++)
                sheet.Cell(r + 3, c + 1).Value = cells[c];
        }

        var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static TrackedOrder WhatsApp(
        int number,
        string name,
        string city,
        decimal price,
        DateOnly orderedOn,
        OrderPaymentMethod method = OrderPaymentMethod.CashOnDelivery
    ) =>
        TrackedOrder
            .Enter(
                number,
                orderedOn.AtTenantMidnight().AddHours(12),
                new OrderCustomer(name, "+905321234567", city, "Merkez", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                method,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, price, new LineAttributes("A"))],
                1,
                Now
            )
            .Value;

    /// <summary>A WhatsApp order whose tracking number a person typed in "Kargo bilgisi".</summary>
    private static TrackedOrder Typed(int number, string trackingNumber)
    {
        var order = WhatsApp(number, "Deniz Aydın", "Bursa", 900m, ShipDay.AddDays(-5));
        Assert.True(
            order
                .RecordShipment(
                    new OrderShipment("DHL", trackingNumber, null, ShipDay.AtTenantMidnight(), null),
                    Now.AddDays(-4)
                )
                .IsSuccess
        );
        return order;
    }

    /// <summary>A web order read from ikas, holding the tracking number ikas wrote on it, or none.</summary>
    private static TrackedOrder Web(int number, string ikasNumber, string? trackingNumber = null) =>
        TrackedOrder.Import(number, WebSource(ikasNumber, trackingNumber), Now);

    /// <summary>What ikas says of a web order: the tracking number it wrote on it, or none.</summary>
    private static ChannelOrder WebSource(string ikasNumber, string? trackingNumber) =>
        DhlParcelTestData.WebSource(ikasNumber, trackingNumber);

    private async Task<int[]> SeedAsync(FakeCurrentUser tenant, params TrackedOrder[] orders)
    {
        await using var db = fixture.CreateContext(tenant);
        db.TrackedOrders.AddRange(orders);
        await db.SaveChangesAsync();
        return [.. orders.Select(o => o.Id)];
    }

    private async Task TurnOnAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(db, Now, CancellationToken.None);
        settings.SetDhlExport(true);
        await db.SaveChangesAsync();
    }

    /// <summary>A tenant of its own with DHL's export turned on.</summary>
    private async Task<FakeCurrentUser> ATenantWithDhlAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        await TurnOnAsync(tenant);
        return tenant;
    }

    private async Task<Result<DhlUploadDto>> ImportAsync(
        FakeCurrentUser tenant,
        Stream file,
        string fileName = "GonderiTakip.xls",
        IInterceptor? interceptor = null,
        IDhlWriteLock? writeLock = null
    )
    {
        await using var db = interceptor is null
            ? fixture.CreateContext(tenant)
            : fixture.CreateContext(tenant, interceptor);
        return await new ImportDhlExportCommandHandler(
            db,
            new FixedTimeProvider(Now),
            Options.Create(new DhlExportOptions { LastRefusedShipDay = Cutoff }),
            writeLock ?? new SqlDhlWriteLock(db)
        ).Handle(new ImportDhlExportCommand(file, fileName), CancellationToken.None);
    }

    private async Task<DhlUploadDto> ImportedAsync(FakeCurrentUser tenant, params Row[] rows)
    {
        using var file = Report(rows);
        var result = await ImportAsync(tenant, file);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<TrackedOrder> OrderAsync(FakeCurrentUser tenant, int id)
    {
        await using var db = fixture.CreateContext(tenant);
        return await db.TrackedOrders.AsNoTracking().SingleAsync(o => o.Id == id);
    }

    private async Task<List<DhlParcel>> ParcelsAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        return await db.DhlParcels.AsNoTracking().OrderBy(p => p.TrackingNumber).ToListAsync();
    }

    private static (int Rows, int Tied, int Updated, int Waiting, int Skipped, int Unreadable) Counts(
        DhlUploadDto upload
    ) => (upload.Rows, upload.Tied, upload.Updated, upload.Waiting, upload.Skipped, upload.Unreadable);

    // ─── Tying ─────────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task ExactlyOneOpenOrder_IsTied_AndShipped()
    {
        var tenant = await ATenantWithDhlAsync();
        var (order, _) = (
            await SeedAsync(
                tenant,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
                // Another customer of the same city and amount: no rule reaches her.
                WhatsApp(2, "Elif Doğan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        ) switch
        {
            [var first, var second] => (first, second),
            _ => throw new InvalidOperationException(),
        };

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000001", ShipDay, "RF1", "ARSLAN ZEYNEP", "AFYON", 1500m)
        );

        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(upload));
        Assert.Equal(Cutoff, upload.LastRefusedShipDay);
        Assert.Equal("GonderiTakip.xls", upload.FileName);
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Null(parcel.WaitReason);
        var tied = await OrderAsync(tenant, order);
        Assert.Equal(
            (
                (int?)parcel.Id,
                TrackedOrderStatus.Shipped,
                TrackedOrder.DhlCarrier,
                "100000000001",
                (DateTimeOffset?)ShipDay.AtTenantMidnight(),
                (CarrierStep?)CarrierStep.OutForDelivery,
                "Alıcı Adresine Yönlendirildi"
            ),
            (
                tied.DhlParcelId,
                tied.Status,
                tied.Carrier,
                tied.TrackingNumber,
                tied.ShippedAt,
                tied.CarrierStep,
                tied.CarrierStatusText
            )
        );
    }

    [RequiresDockerFact]
    public async Task TwoOrdersThatFit_TieNeither_AndTheParcelWaits()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-1))
        );

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000001", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m)
        );

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(upload));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Equal((DhlWaitReason?)DhlWaitReason.NoOrder, parcel.WaitReason);
        foreach (var id in ids)
            Assert.Null((await OrderAsync(tenant, id)).DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task AnIkasParcel_TiesItsWebOrder_ByNumber()
    {
        var tenant = await ATenantWithDhlAsync();
        var (web, _) = (await SeedAsync(tenant, Web(1, "2822"), Web(2, "2823"))) switch
        {
            [var a, var b] => (a, b),
            _ => throw new InvalidOperationException(),
        };

        // No name, city or amount check: the reference names the order.
        var upload = await ImportedAsync(
            tenant,
            new Row(
                "100000000002",
                ShipDay,
                "IK-680901-2822-1",
                "BAŞKA BİRİ",
                "VAN",
                0m,
                "Teslim Edildi",
                "Teslim",
                DeliveredOn: ShipDay.AddDays(2)
            )
        );

        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(upload));
        var tied = await OrderAsync(tenant, web);
        Assert.Equal(
            (
                OrderChannel.Web,
                TrackedOrderStatus.Delivered,
                "100000000002",
                (DateTimeOffset?)ShipDay.AddDays(2).AtTenantMidnight()
            ),
            (tied.Channel, tied.Status, tied.TrackingNumber, tied.DeliveredAt)
        );
        Assert.NotNull(tied.DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task ATrackingNumberAlreadyOnAnOrder_WinsOverEveryRule()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            Typed(1, "100000000003"),
            // The ikas order its reference names, and a WhatsApp order that fits by name, city and amount.
            Web(2, "2822"),
            WhatsApp(3, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
        );

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000003", ShipDay, "IK-680901-2822-1", "ZEYNEP ARSLAN", "AFYON", 1500m)
        );

        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(upload));
        Assert.NotNull((await OrderAsync(tenant, ids[0])).DhlParcelId);
        Assert.Null((await OrderAsync(tenant, ids[1])).DhlParcelId);
        Assert.Null((await OrderAsync(tenant, ids[2])).DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task AnIkasOrderHoldingAnotherNumber_LeavesTheParcelWaiting()
    {
        var tenant = await ATenantWithDhlAsync();
        var web = (await SeedAsync(tenant, Web(1, "2822", trackingNumber: "555555555555")))[0];

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000004", ShipDay, "IK-680901-2822-1", "SELİN KAYA", "İSTANBUL", 0m)
        );

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(upload));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Equal(
            ((DhlWaitReason?)DhlWaitReason.OrderHasOtherNumber, (int?)web),
            (parcel.WaitReason, parcel.WaitOrderId)
        );
        var untouched = await OrderAsync(tenant, web);
        Assert.Equal(("555555555555", (int?)null), (untouched.TrackingNumber, untouched.DhlParcelId));
    }

    [RequiresDockerFact]
    public async Task ASecondParcelForAnOrderHoldingOne_Waits()
    {
        var tenant = await ATenantWithDhlAsync();
        var web = (await SeedAsync(tenant, Web(1, "2822")))[0];
        await ImportedAsync(tenant, new Row("100000000005", ShipDay, "IK-680901-2822-1", "SELİN KAYA", "İSTANBUL", 0m));

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000006", ShipDay.AddDays(1), "IK-680901-2822-2", "SELİN KAYA", "İSTANBUL", 0m)
        );

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(upload));
        var second = (await ParcelsAsync(tenant)).Single(p => p.TrackingNumber == "100000000006");
        Assert.Equal(
            ((DhlWaitReason?)DhlWaitReason.OrderHasParcel, (int?)web),
            (second.WaitReason, second.WaitOrderId)
        );
        Assert.Equal("100000000005", (await OrderAsync(tenant, web)).TrackingNumber);
    }

    // ─── The cutoff, the same file again, the same number twice ────────────

    [RequiresDockerFact]
    public async Task RowsOnOrBeforeTheCutoff_TouchNothing_AndAreCounted()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (
            await SeedAsync(tenant, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, Cutoff.AddDays(-3)))
        )[0];

        var upload = await ImportedAsync(
            tenant,
            // Would tie the order, but it left on the cutoff day.
            new Row("100000000007", Cutoff, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m),
            new Row("100000000008", Cutoff.AddDays(1), "RF2", "KİMSE YOK", "VAN", 700m)
        );

        Assert.Equal((2, 0, 0, 1, 1, 0), Counts(upload));
        Assert.Equal(["100000000008"], (await ParcelsAsync(tenant)).Select(p => p.TrackingNumber));
        Assert.Null((await OrderAsync(tenant, order)).DhlParcelId);
    }

    /// <summary>The journal keeps the days the report's title names, its rows before the cutoff included.</summary>
    [RequiresDockerFact]
    public async Task AnUpload_KeepsTheDaysItsReportCovers()
    {
        var tenant = await ATenantWithDhlAsync();

        var upload = await ImportedAsync(tenant, new Row("100000000009", Cutoff, "RF1", "KİMSE YOK", "VAN", 700m));

        Assert.Equal(
            ((DateOnly?)new DateOnly(2026, 10, 1), (DateOnly?)new DateOnly(2026, 11, 2)),
            (upload.RangeFrom, upload.RangeTo)
        );
        await using var db = fixture.CreateContext(tenant);
        var kept = await db.DhlUploads.AsNoTracking().SingleAsync();
        Assert.Equal((upload.RangeFrom, upload.RangeTo), (kept.RangeFrom, kept.RangeTo));
    }

    [RequiresDockerFact]
    public async Task TheSameFileTwice_TiesNothingTwice_AndCountsUpdated()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            Web(2, "2822")
        );
        Row[] rows =
        [
            new("100000000011", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m),
            new("100000000012", ShipDay, "IK-680901-2822-1", "SELİN KAYA", "İSTANBUL", 0m),
            new("100000000013", ShipDay, "RF3", "KİMSE YOK", "VAN", 700m),
        ];

        var first = await ImportedAsync(tenant, rows);
        int events;
        await using (var read = fixture.CreateContext(tenant))
            events = await read.TrackedOrders.Where(o => o.Id == ids[0]).SelectMany(o => o.Events).CountAsync();
        var second = await ImportedAsync(tenant, rows);

        Assert.Equal((3, 2, 0, 1, 0, 0), Counts(first));
        Assert.Equal((3, 0, 2, 1, 0, 0), Counts(second));
        Assert.Equal(
            ["100000000011", "100000000012", "100000000013"],
            (await ParcelsAsync(tenant)).Select(p => p.TrackingNumber)
        );
        await using var db = fixture.CreateContext(tenant);
        Assert.Equal(2, await db.DhlUploads.CountAsync());
        // The same row again is no step of the order's history.
        Assert.Equal(events, await db.TrackedOrders.Where(o => o.Id == ids[0]).SelectMany(o => o.Events).CountAsync());
    }

    [RequiresDockerFact]
    public async Task TheSameNumberTwiceInOneFile_IsOneParcel_ReadInSheetOrder()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (
            await SeedAsync(tenant, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)))
        )[0];

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000014", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m),
            new Row(
                "100000000014",
                ShipDay,
                "RF1",
                "ZEYNEP ARSLAN",
                "AFYON",
                1500m,
                "Teslim Edildi",
                "Teslim",
                DeliveredOn: ShipDay.AddDays(2)
            )
        );

        // One box, one parcel: tied by its first row and updated by its second is counted once, as tied.
        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(upload));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Equal(CarrierStep.Delivered, parcel.Step);
        Assert.Equal(TrackedOrderStatus.Delivered, (await OrderAsync(tenant, order)).Status);
    }

    /// <summary>The upload counts parcels, each by its last placement: a number twice is one parcel, a repeated waiting one waits once.</summary>
    [RequiresDockerFact]
    public async Task ANumberTwiceInOneFile_IsCountedOnce_ByItsLastPlacement()
    {
        var tenant = await ATenantWithDhlAsync();

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000016", ShipDay, "RF1", "KİMSE YOK", "VAN", 700m),
            new Row("100000000016", ShipDay, "RF1", "KİMSE YOK", "VAN", 700m),
            new Row("100000000017", ShipDay, "RF2", "BAŞKA YOK", "VAN", 800m)
        );

        Assert.Equal((2, 0, 0, 2, 0, 0), Counts(upload));
    }

    [RequiresDockerFact]
    public async Task AParcelTiedToTwoOrders_UpdatesBoth()
    {
        var tenant = await ATenantWithDhlAsync();
        // The customer's two orders sent in one box, the number typed on both.
        var ids = await SeedAsync(tenant, Typed(1, "100000000015"), Typed(2, "100000000015"));

        var first = await ImportedAsync(tenant, new Row("100000000015", ShipDay, "RF1", "DENİZ AYDIN", "BURSA", 1800m));
        var second = await ImportedAsync(
            tenant,
            new Row(
                "100000000015",
                ShipDay,
                "RF1",
                "DENİZ AYDIN",
                "BURSA",
                1800m,
                "Teslim Edildi",
                "Teslim",
                DeliveredOn: ShipDay.AddDays(1)
            )
        );

        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(first));
        Assert.Equal((1, 0, 1, 0, 0, 0), Counts(second));
        foreach (var id in ids)
            Assert.Equal(TrackedOrderStatus.Delivered, (await OrderAsync(tenant, id)).Status);
    }

    /// <summary>An order tied by name, city and amount leaves the list: the customer's next parcel finds her other order.</summary>
    [RequiresDockerFact]
    public async Task AnOrderTiedInTheFile_IsNoCandidateForTheNextRow()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-1))
        );

        var upload = await ImportedAsync(
            tenant,
            // Only the first order was placed by the first parcel's day; both by the second's — but one is taken.
            new Row("100000000021", ShipDay.AddDays(-2), "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m),
            new Row("100000000022", ShipDay, "RF2", "ZEYNEP ARSLAN", "AFYON", 1500m)
        );

        Assert.Equal((2, 2, 0, 0, 0, 0), Counts(upload));
        Assert.Equal("100000000021", (await OrderAsync(tenant, ids[0])).TrackingNumber);
        Assert.Equal("100000000022", (await OrderAsync(tenant, ids[1])).TrackingNumber);
    }

    // ─── DHL is the only authority: an order shipped by hand, without a number ─

    /// <summary>A WhatsApp order a person marked in "Kargo bilgisi" with a carrier and a day, but no tracking number.</summary>
    private static TrackedOrder ShippedByHand(
        int number,
        string name,
        string city,
        decimal price,
        DateTimeOffset? deliveredAt = null
    )
    {
        var order = WhatsApp(number, name, city, price, ShipDay.AddDays(-5));
        Assert.True(
            order
                .RecordShipment(
                    new OrderShipment("DHL eCommerce", null, null, ShipDay.AddDays(-4).AtTenantMidnight(), deliveredAt),
                    Now.AddDays(-4)
                )
                .IsSuccess
        );
        Assert.Equal(deliveredAt is null ? TrackedOrderStatus.Shipped : TrackedOrderStatus.Delivered, order.Status);
        Assert.Null(order.TrackingNumber);
        return order;
    }

    [RequiresDockerFact]
    public async Task AnOrderShippedByHandWithoutANumber_IsTied_AndDhlsParcelReplacesWhatWasTyped()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (await SeedAsync(tenant, ShippedByHand(1, "Gizem Çelik", "Gaziantep", 2000m)))[0];

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000041", ShipDay, "RF1", "ÇELİK GİZEM", "GAZİANTEP", 2000m)
        );

        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(upload));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        var tied = await OrderAsync(tenant, order);
        Assert.Equal(
            (
                (int?)parcel.Id,
                TrackedOrderStatus.Shipped,
                TrackedOrder.DhlCarrier,
                "100000000041",
                (DateTimeOffset?)ShipDay.AtTenantMidnight(),
                "Alıcı Adresine Yönlendirildi"
            ),
            (tied.DhlParcelId, tied.Status, tied.Carrier, tied.TrackingNumber, tied.ShippedAt, tied.CarrierStatusText)
        );
    }

    /// <summary>DHL says what the parcel is: a hand-delivered order whose parcel is still on the road is Kargoda, a hand-Kargoda one DHL delivered is Teslim edildi.</summary>
    [RequiresDockerFact]
    public async Task DhlsStepSetsTheStatus_OverWhatAPersonMarked()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            ShippedByHand(1, "Gizem Çelik", "Gaziantep", 2000m, deliveredAt: ShipDay.AddDays(-2).AtTenantMidnight()),
            ShippedByHand(2, "Mert Yalman", "Konya", 1200m)
        );

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000042", ShipDay, "RF1", "GİZEM ÇELİK", "GAZİANTEP", 2000m, "Dağıtım Merkezinde", "Yolda"),
            new Row(
                "100000000043",
                ShipDay,
                "RF2",
                "MERT YALMAN",
                "KONYA",
                1200m,
                "Teslim Edildi",
                "Teslim",
                DeliveredOn: ShipDay.AddDays(2)
            )
        );

        Assert.Equal((2, 2, 0, 0, 0, 0), Counts(upload));
        var onTheRoad = await OrderAsync(tenant, ids[0]);
        Assert.Equal(
            (TrackedOrderStatus.Shipped, (DateTimeOffset?)null, "Dağıtım Merkezinde"),
            (onTheRoad.Status, onTheRoad.DeliveredAt, onTheRoad.CarrierStatusText)
        );
        var delivered = await OrderAsync(tenant, ids[1]);
        Assert.Equal(
            (TrackedOrderStatus.Delivered, (DateTimeOffset?)ShipDay.AddDays(2).AtTenantMidnight()),
            (delivered.Status, delivered.DeliveredAt)
        );
    }

    /// <summary>The hand state is not restored: untying leaves the order Hazırlanıyor with no parcel field.</summary>
    [RequiresDockerFact]
    public async Task UntyingAnOrderThatWasShippedByHand_LeavesItOpen()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (await SeedAsync(tenant, ShippedByHand(1, "Gizem Çelik", "Gaziantep", 2000m)))[0];
        await ImportedAsync(tenant, new Row("100000000044", ShipDay, "RF1", "GİZEM ÇELİK", "GAZİANTEP", 2000m));

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.True((await db.TrackedOrders.SingleAsync(o => o.Id == order)).DropDhlParcel(Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        var open = await OrderAsync(tenant, order);
        Assert.Equal(
            (TrackedOrderStatus.Open, (int?)null, (string?)null, (string?)null, (DateTimeOffset?)null),
            (open.Status, open.DhlParcelId, open.Carrier, open.TrackingNumber, open.ShippedAt)
        );
    }

    [RequiresDockerFact]
    public async Task AnOrderShippedByHandWithADifferentNumber_IsNotTied()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (await SeedAsync(tenant, Typed(1, "555555555555")))[0];

        var upload = await ImportedAsync(tenant, new Row("100000000045", ShipDay, "RF1", "DENİZ AYDIN", "BURSA", 900m));

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(upload));
        var untouched = await OrderAsync(tenant, order);
        Assert.Equal(("555555555555", (int?)null), (untouched.TrackingNumber, untouched.DhlParcelId));
    }

    // ─── A person's untie, and two uploads at once ─────────────────────────

    /// <summary>
    /// "Eşleşmeyi kaldır" is a person's decision: the next upload of the same rows ties neither parcel again — not the
    /// WhatsApp one by name, city and amount, not the ikas one by its order number — until a person ties it.
    /// </summary>
    [RequiresDockerFact]
    public async Task AParcelAPersonUntied_WaitsForAPerson_UntilAPersonTiesIt()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            Web(2, "2822")
        );
        Row[] rows =
        [
            new("100000000023", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m),
            new("100000000024", ShipDay, "IK-680901-2822-1", "SELİN KAYA", "İSTANBUL", 0m),
        ];
        Assert.Equal((2, 2, 0, 0, 0, 0), Counts(await ImportedAsync(tenant, rows)));

        await using (var db = fixture.CreateContext(tenant))
        {
            foreach (var order in await db.TrackedOrders.Where(o => ids.Contains(o.Id)).ToListAsync())
                Assert.True(order.DropDhlParcel(Now).IsSuccess);
            foreach (var parcel in await db.DhlParcels.ToListAsync())
                parcel.Untied();
            await db.SaveChangesAsync();
        }

        var again = await ImportedAsync(tenant, rows);

        Assert.Equal((2, 0, 0, 2, 0, 0), Counts(again));
        Assert.All(
            await ParcelsAsync(tenant),
            p => Assert.Equal((DhlWaitReason?)DhlWaitReason.UntiedByHand, p.WaitReason)
        );
        foreach (var id in ids)
            Assert.Null((await OrderAsync(tenant, id)).DhlParcelId);

        // A person ties the WhatsApp parcel back: it waits no longer, and the next upload updates it.
        await using (var db = fixture.CreateContext(tenant))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == ids[0]);
            var parcel = await db.DhlParcels.SingleAsync(p => p.TrackingNumber == "100000000023");
            Assert.True(order.TakeDhlParcel(parcel.Id, DhlParcelStates.Of(parcel), Now).IsSuccess);
            parcel.Tied();
            await db.SaveChangesAsync();
        }

        Assert.Equal((2, 0, 1, 1, 0, 0), Counts(await ImportedAsync(tenant, rows)));
        Assert.Null((await ParcelsAsync(tenant)).Single(p => p.TrackingNumber == "100000000023").WaitReason);
    }

    /// <summary>
    /// "Yok say" is a person's decision too: the next upload of the same parcel brings its news (delivered) but neither ties it
    /// — an order that fits it by name, city and amount now exists — nor makes it wait again; the summary counts it apart.
    /// </summary>
    [RequiresDockerFact]
    public async Task AParcelAPersonSetAside_IsNotTiedNorMadeToWaitAgain_ButStillTakesItsRow()
    {
        var tenant = await ATenantWithDhlAsync();
        var first = await ImportedAsync(tenant, new Row("100000000061", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m));
        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(first));
        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.True((await db.DhlParcels.SingleAsync()).Dismiss().IsSuccess);
            await db.SaveChangesAsync();
        }
        var order = (
            await SeedAsync(tenant, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)))
        )[0];

        var again = await ImportedAsync(
            tenant,
            new Row("100000000061", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m, "Teslim Edildi", "Teslim", ShipDay.AddDays(2))
        );

        Assert.Equal((1, 0, 0, 0, 0, 0), Counts(again));
        Assert.Equal((1, 1), (again.Dismissed, again.Rows));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Equal(((DhlWaitReason?)DhlWaitReason.Dismissed, CarrierStep.Delivered), (parcel.WaitReason, parcel.Step));
        Assert.Null((await OrderAsync(tenant, order)).DhlParcelId);
    }

    /// <summary>
    /// A web order that carries DHL's tracking number is tied to its parcel by that number. A person untying it takes the
    /// number off the order, and ikas writes it back on its next read: the same number is on an order again, and the
    /// import must not read that as the tie a person undid — only a person ties it back.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnIkasParcelAPersonUntied_IsNotTiedAgain_WhenIkasWritesItsNumberBack()
    {
        var tenant = await ATenantWithDhlAsync();
        var web = (await SeedAsync(tenant, Web(1, "2822", trackingNumber: "100000000028")))[0];
        Row row = new("100000000028", ShipDay, "IK-680901-2822-1", "SELİN KAYA", "İSTANBUL", 0m);
        Assert.Equal((1, 1, 0, 0, 0, 0), Counts(await ImportedAsync(tenant, row)));

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.True((await db.TrackedOrders.SingleAsync(o => o.Id == web)).DropDhlParcel(Now).IsSuccess);
            (await db.DhlParcels.SingleAsync()).Untied();
            await db.SaveChangesAsync();
        }
        await using (var db = fixture.CreateContext(tenant))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == web);
            Assert.True(order.ApplyChannel(WebSource("2822", trackingNumber: "100000000028"), Now.AddHours(1)));
            await db.SaveChangesAsync();
        }
        Assert.Equal("100000000028", (await OrderAsync(tenant, web)).TrackingNumber);

        var again = await ImportedAsync(tenant, row);

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(again));
        Assert.Equal((DhlWaitReason?)DhlWaitReason.UntiedByHand, Assert.Single(await ParcelsAsync(tenant)).WaitReason);
        Assert.Null((await OrderAsync(tenant, web)).DhlParcelId);
    }

    /// <summary>Runs <paramref name="first"/> once, just before the first save that adds a parcel — losing the race to it.</summary>
    private sealed class BeforeTheFirstParcelIsSaved(Func<Task> first) : SaveChangesInterceptor
    {
        private bool _ran;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_ran && eventData.Context!.ChangeTracker.Entries<DhlParcel>().Any(e => e.State == EntityState.Added))
            {
                _ran = true;
                await first();
            }
            return result;
        }
    }

    /// <summary>
    /// Two people upload the same report at once: the second, about to save the parcels the first has just saved, meets
    /// them at the unique number, reads them again and ends as an update — no error, one parcel per number.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSameReportUploadedTwiceAtOnce_BothSucceed_OneParcelPerNumber()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (
            await SeedAsync(tenant, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)))
        )[0];
        Row[] rows =
        [
            new("100000000025", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m),
            new("100000000026", ShipDay, "RF2", "KİMSE YOK", "VAN", 700m),
        ];
        DhlUploadDto? first = null;

        using var file = Report(rows);
        var second = await ImportAsync(
            tenant,
            file,
            interceptor: new BeforeTheFirstParcelIsSaved(async () => first = await ImportedAsync(tenant, rows)),
            // The lock keeps two uploads of a tenant apart, so this one stands in for the write that got past it.
            writeLock: new NoDhlWriteLock()
        );

        Assert.True(second.IsSuccess, second.IsFailure ? second.Error.Code : null);
        Assert.Equal((2, 1, 0, 1, 0, 0), Counts(first!));
        Assert.Equal((2, 0, 1, 1, 0, 0), Counts(second.Value));
        Assert.Equal(["100000000025", "100000000026"], (await ParcelsAsync(tenant)).Select(p => p.TrackingNumber));
        Assert.NotNull((await OrderAsync(tenant, order)).DhlParcelId);
    }

    /// <summary>A failed save that is no lost race is not dressed up as one: it surfaces, and nothing is kept.</summary>
    [RequiresDockerFact]
    public async Task AFailedSaveThatIsNoRace_Surfaces()
    {
        var tenant = await ATenantWithDhlAsync();
        using var file = Report(new Row("100000000027", ShipDay, "RF1", "KİMSE YOK", "VAN", 700m));

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            ImportAsync(
                tenant,
                file,
                interceptor: new BeforeTheFirstParcelIsSaved(() => throw new DbUpdateException("The disk is full."))
            )
        );
        Assert.Empty(await ParcelsAsync(tenant));
    }

    /// <summary>The rules read what they need once per upload, never per row: forty rows read as often as two.</summary>
    [RequiresDockerFact]
    public async Task TheReads_DoNotGrowWithTheRows()
    {
        static Row[] Rows(int count) =>
            [
                .. Enumerable
                    .Range(1, count)
                    .Select(i => new Row(
                        (200000000000 + i).ToString(CultureInfo.InvariantCulture),
                        ShipDay.AddDays(-(i % 5)),
                        i % 2 == 0 ? $"IK-680901-{3000 + i}-1" : $"RF{i}",
                        $"MÜŞTERİ {i}",
                        "VAN",
                        100m + i
                    )),
            ];

        async Task<int> ReadsAsync(int count)
        {
            var tenant = await ATenantWithDhlAsync();
            await SeedAsync(tenant, Web(1, "3002"), WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay));
            var spy = new StatementSpy();
            using var file = Report(Rows(count));
            Assert.True((await ImportAsync(tenant, file, interceptor: spy)).IsSuccess);
            return spy.Sent.Count(s => s.Sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(await ReadsAsync(2), await ReadsAsync(40));
    }

    // ─── What the summary names ────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task ARowThatIsNoParcel_IsNamedInTheSummary_AndKept()
    {
        var tenant = await ATenantWithDhlAsync();

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000016", ShipDay, "RF1", "KİMSE YOK", "VAN", 700m),
            new Row("100000000017", ShipDay, "RF2", "", "VAN", 700m)
        );

        Assert.Equal((2, 0, 0, 1, 0, 1), Counts(upload));
        Assert.Equal([new DhlUnreadRowDto(4, "100000000017", DhlUnreadReason.NoRecipient)], upload.UnreadRows);
        await using var db = fixture.CreateContext(tenant);
        var kept = await db.DhlUploads.AsNoTracking().SingleAsync(u => u.Id == upload.Id);
        Assert.Equal(1, kept.Unreadable);
        Assert.Equal(["100000000017"], kept.UnreadTrackingNumbers);
    }

    /// <summary>A row that is no parcel but left on or before the cutoff is skipped like any other such row, not named.</summary>
    [RequiresDockerFact]
    public async Task AnUnreadableRowOnOrBeforeTheCutoff_IsSkipped()
    {
        var tenant = await ATenantWithDhlAsync();

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000028", Cutoff, "RF1", "", "VAN", 700m),
            new Row("100000000029", Cutoff.AddDays(1), "RF2", "", "VAN", 700m)
        );

        Assert.Equal((2, 0, 0, 0, 1, 1), Counts(upload));
        Assert.Equal([new DhlUnreadRowDto(4, "100000000029", DhlUnreadReason.NoRecipient)], upload.UnreadRows);
    }

    // ─── Tenants, the switch, a file that is no report ─────────────────────

    [RequiresDockerFact]
    public async Task AnotherTenantsOrder_IsNeverTied()
    {
        var tenant = await ATenantWithDhlAsync();
        var other = await ATenantWithDhlAsync();
        var others = (
            await SeedAsync(other, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)))
        )[0];

        var upload = await ImportedAsync(
            tenant,
            new Row("100000000018", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m)
        );

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(upload));
        Assert.Equal((DhlWaitReason?)DhlWaitReason.NoOrder, Assert.Single(await ParcelsAsync(tenant)).WaitReason);
        Assert.Null((await OrderAsync(other, others)).DhlParcelId);
        Assert.Empty(await ParcelsAsync(other));
    }

    [RequiresDockerFact]
    public async Task TheSwitchOff_RefusesTheUpload()
    {
        var tenant = FakeCurrentUser.ATenant();
        using var file = Report(new Row("100000000019", ShipDay, "RF1", "KİMSE YOK", "VAN", 700m));

        var result = await ImportAsync(tenant, file);

        Assert.Equal(OrderTrackingErrors.DhlOff, result.Error);
        Assert.Empty(await ParcelsAsync(tenant));
    }

    [RequiresDockerFact]
    public async Task AFileThatIsNoReport_WritesNothing()
    {
        var tenant = await ATenantWithDhlAsync();
        using var file = new MemoryStream("GONDERI NO;ALICI ADI\n1;AYŞE"u8.ToArray());

        var result = await ImportAsync(tenant, file);

        Assert.Equal(OrderTrackingErrors.DhlUnreadable, result.Error);
        Assert.Empty(await ParcelsAsync(tenant));
        await using var db = fixture.CreateContext(tenant);
        Assert.Equal(0, await db.DhlUploads.CountAsync());
    }

    // ─── DHL's own .xls, end to end ────────────────────────────────────────

    /// <summary>
    /// The committed BIFF sample (<c>Fixtures/dhl-report-sample.xls</c>, invented rows) through the whole import: its
    /// WhatsApp parcel ties by name, city and amount, its ikas parcel by the order number, its third by the number typed.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBiffSample_ImportsEndToEnd()
    {
        var tenant = await ATenantWithDhlAsync();
        var ids = await SeedAsync(
            tenant,
            WhatsApp(1, "Çağlar Şahin", "İzmir", 1500m, new DateOnly(2026, 10, 27)),
            Web(2, "1"),
            Typed(3, "100000000003")
        );
        using var file = File.OpenRead(
            Path.Combine(AppContext.BaseDirectory, "OrderTracking", "Fixtures", "dhl-report-sample.xls")
        );

        var result = await ImportAsync(tenant, file, "dhl-report-sample.xls");

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal((3, 3, 0, 0, 0, 0), Counts(result.Value));
        Assert.Empty(result.Value.UnreadRows);
        var orders = new List<TrackedOrder>();
        foreach (var id in ids)
            orders.Add(await OrderAsync(tenant, id));
        Assert.Equal(
            [
                ("100000000001", TrackedOrderStatus.Delivered, (CarrierStep?)CarrierStep.Delivered),
                ("100000000002", TrackedOrderStatus.Shipped, CarrierStep.InTransit),
                ("100000000003", TrackedOrderStatus.Shipped, CarrierStep.ComingBack),
            ],
            orders.Select(o => (o.TrackingNumber, o.Status, o.CarrierStep))
        );
    }

    // ─── The form, and where the cutoff comes from ─────────────────────────

    [Theory]
    [InlineData("GonderiTakip - 2026-11-02T172828.419.xls", true)]
    [InlineData("rapor.XLSX", true)]
    [InlineData("rapor.csv", false)]
    [InlineData("rapor", false)]
    public void TheFile_IsAnXlsOrXlsx(string fileName, bool valid)
    {
        var result = new ImportDhlExportCommandValidator(new FakeLocalizer()).TestValidate(
            new ImportDhlExportCommand(new MemoryStream(), fileName)
        );

        Assert.Equal(valid, result.IsValid);
    }

    /// <summary>
    /// Production reads the cutoff from no file: <c>appsettings.json</c> and <c>appsettings.Production.json</c> leave it at
    /// its default, the day before the export starts counting (2026-11-04: nothing shipped before 5 Nov is read). A section
    /// added to either would move it silently.
    /// </summary>
    [Fact]
    public void Production_KeepsTheCutoffAtItsDefault()
    {
        var api = Path.Combine(RepositoryRoot.Path, "src", "backend", "Api");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(api, "appsettings.json"), optional: false)
            .AddJsonFile(Path.Combine(api, "appsettings.Production.json"), optional: false)
            .Build();

        var options =
            configuration.GetSection(DhlExportOptions.SectionName).Get<DhlExportOptions>() ?? new DhlExportOptions();

        Assert.Equal(new DateOnly(2026, 11, 4), options.LastRefusedShipDay);
    }
}

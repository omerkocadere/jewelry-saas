using System.Globalization;
using ClosedXML.Excel;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.ImportDhlExport;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// DHL's shipment export uploaded against a real database: each parcel ties itself to its order by the first rule that
/// fits — already tied, the same tracking number, the ikas order number, exactly one open WhatsApp order — or waits for a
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
        TrackedOrder.Import(
            number,
            new ChannelOrder(
                "ikas-" + ikasNumber,
                ikasNumber,
                Now.AddDays(-10),
                new OrderCustomer("Selin Kaya", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
                [
                    new OrderLineDraft(
                        null,
                        "p-1",
                        "Harf Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes("A"),
                        ExternalLineId: "l-" + ikasNumber
                    ),
                ],
                0m,
                1000m,
                OrderPaymentMethod.CreditCard,
                null,
                null,
                1,
                trackingNumber is null ? TrackedOrderStatus.Open : TrackedOrderStatus.Shipped,
                new OrderShipment(
                    trackingNumber is null ? null : "DHL",
                    trackingNumber,
                    null,
                    trackingNumber is null ? null : Now.AddDays(-6),
                    null
                ),
                null,
                Now.AddDays(-10)
            ),
            Now
        );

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
        StatementSpy? spy = null
    )
    {
        await using var db = spy is null ? fixture.CreateContext(tenant) : fixture.CreateContext(tenant, spy);
        return await new ImportDhlExportCommandHandler(
            db,
            new FixedTimeProvider(Now),
            Options.Create(new DhlExportOptions { LastRefusedShipDay = Cutoff })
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

    private static (int Rows, int Tied, int Updated, int Waiting, int Skipped, int Unreadable) Counts(DhlUploadDto upload) =>
        (upload.Rows, upload.Tied, upload.Updated, upload.Waiting, upload.Skipped, upload.Unreadable);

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

        var upload = await ImportedAsync(tenant, new Row("100000000001", ShipDay, "RF1", "ARSLAN ZEYNEP", "AFYON", 1500m));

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
            (tied.DhlParcelId, tied.Status, tied.Carrier, tied.TrackingNumber, tied.ShippedAt, tied.CarrierStep, tied.CarrierStatusText)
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

        var upload = await ImportedAsync(tenant, new Row("100000000001", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m));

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
            (OrderChannel.Web, TrackedOrderStatus.Delivered, "100000000002", (DateTimeOffset?)ShipDay.AddDays(2).AtTenantMidnight()),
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

        var upload = await ImportedAsync(tenant, new Row("100000000004", ShipDay, "IK-680901-2822-1", "SELİN KAYA", "İSTANBUL", 0m));

        Assert.Equal((1, 0, 0, 1, 0, 0), Counts(upload));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Equal(((DhlWaitReason?)DhlWaitReason.OrderHasOtherNumber, (int?)web), (parcel.WaitReason, parcel.WaitOrderId));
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
        Assert.Equal(((DhlWaitReason?)DhlWaitReason.OrderHasParcel, (int?)web), (second.WaitReason, second.WaitOrderId));
        Assert.Equal("100000000005", (await OrderAsync(tenant, web)).TrackingNumber);
    }

    // ─── The cutoff, the same file again, the same number twice ────────────

    [RequiresDockerFact]
    public async Task RowsOnOrBeforeTheCutoff_TouchNothing_AndAreCounted()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (await SeedAsync(tenant, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, Cutoff.AddDays(-3))))[0];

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
        Assert.Equal(["100000000011", "100000000012", "100000000013"], (await ParcelsAsync(tenant)).Select(p => p.TrackingNumber));
        await using var db = fixture.CreateContext(tenant);
        Assert.Equal(2, await db.DhlUploads.CountAsync());
        // The same row again is no step of the order's history.
        Assert.Equal(
            events,
            await db.TrackedOrders.Where(o => o.Id == ids[0]).SelectMany(o => o.Events).CountAsync()
        );
    }

    [RequiresDockerFact]
    public async Task TheSameNumberTwiceInOneFile_IsOneParcel_ReadInSheetOrder()
    {
        var tenant = await ATenantWithDhlAsync();
        var order = (await SeedAsync(tenant, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))))[0];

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

        Assert.Equal((2, 1, 1, 0, 0, 0), Counts(upload));
        var parcel = Assert.Single(await ParcelsAsync(tenant));
        Assert.Equal(CarrierStep.Delivered, parcel.Step);
        Assert.Equal(TrackedOrderStatus.Delivered, (await OrderAsync(tenant, order)).Status);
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
            Assert.True((await ImportAsync(tenant, file, spy: spy)).IsSuccess);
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

    // ─── Tenants, the switch, a file that is no report ─────────────────────

    [RequiresDockerFact]
    public async Task AnotherTenantsOrder_IsNeverTied()
    {
        var tenant = await ATenantWithDhlAsync();
        var other = await ATenantWithDhlAsync();
        var others = (await SeedAsync(other, WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))))[0];

        var upload = await ImportedAsync(tenant, new Row("100000000018", ShipDay, "RF1", "ZEYNEP ARSLAN", "AFYON", 1500m));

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
    /// its default, the day the export starts counting (2026-11-03). A section added to either would move it silently.
    /// </summary>
    [Fact]
    public void Production_KeepsTheCutoffAtItsDefault()
    {
        var api = Path.Combine(RepositoryRoot.Path, "src", "backend", "Api");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(api, "appsettings.json"), optional: false)
            .AddJsonFile(Path.Combine(api, "appsettings.Production.json"), optional: false)
            .Build();

        var options = configuration.GetSection(DhlExportOptions.SectionName).Get<DhlExportOptions>() ?? new DhlExportOptions();

        Assert.Equal(new DateOnly(2026, 11, 3), options.LastRefusedShipDay);
    }
}

using System.Globalization;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// An order holding DHL's parcel against a real database: the tie is stored and read back, the "Çakışma" query finds a
/// cancelled order holding one, and the table refuses DHL's fields without their parcel, a parcel of another tenant, and
/// the deletion of a parcel an order holds.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DhlParcelSqlTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Typed(int number) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddDays(-3),
                new OrderCustomer("Ayşe Yılmaz", "+905321234567", "Afyonkarahisar", "Merkez", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
                1,
                Now.AddDays(-3)
            )
            .Value;

    private static DhlParcel Parcel(string number) =>
        DhlParcel
            .From(
                new DhlParcelData(
                    number,
                    new DateOnly(2026, 10, 30),
                    "RF-1",
                    "AYŞE YILMAZ",
                    "AFYON",
                    1500m,
                    "Teslim Edildi",
                    "Teslim",
                    new DateOnly(2026, 11, 1),
                    null,
                    null,
                    "SUBE.NET"
                ),
                Now
            )
            .Value;

    private static DhlParcelState StateOf(DhlParcel parcel) =>
        new(
            parcel.TrackingNumber,
            new DateTimeOffset(parcel.ShippedOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            new DateTimeOffset(parcel.DeliveredOn!.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            null,
            parcel.Step,
            parcel.StatusText
        );

    private async Task<int> SaveParcelAsync(FakeCurrentUser tenant, string number)
    {
        await using var db = fixture.CreateContext(tenant);
        var parcel = Parcel(number);
        db.DhlParcels.Add(parcel);
        await db.SaveChangesAsync();
        return parcel.Id;
    }

    /// <summary>An order of <paramref name="tenant"/>'s, saved holding its parcel; cancelled first when asked.</summary>
    private async Task<(int Order, int Parcel)> TiedAsync(FakeCurrentUser tenant, int number, bool cancelled = false)
    {
        await using var db = fixture.CreateContext(tenant);
        var parcel = Parcel(Guid.NewGuid().ToString("N")[..12]);
        db.DhlParcels.Add(parcel);
        await db.SaveChangesAsync();

        var order = Typed(number);
        if (cancelled)
            order.Cancel(Now.AddDays(-1), await fixture.CancelReasonAsync(tenant));
        Assert.True(order.TakeDhlParcel(parcel.Id, StateOf(parcel), Now).IsSuccess);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return (order.Id, parcel.Id);
    }

    private async Task<Exception?> RefusedAsync(FakeCurrentUser tenant, string sql)
    {
        await using var db = fixture.CreateContext(tenant);
        return await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(sql));
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    [RequiresDockerFact]
    public async Task AnOrderHoldsItsParcel_AndACancelledOneIsADhlConflict()
    {
        var tenant = FakeCurrentUser.ATenant();
        var (open, parcel) = await TiedAsync(tenant, 1);
        var (cancelled, _) = await TiedAsync(tenant, 2, cancelled: true);

        await using var read = fixture.CreateContext(tenant);
        var held = await read.TrackedOrders.AsNoTracking().SingleAsync(o => o.Id == open);
        Assert.Equal(
            (parcel, CarrierStep.Delivered, "Teslim Edildi", TrackedOrderStatus.Delivered),
            (held.DhlParcelId!.Value, held.CarrierStep!.Value, held.CarrierStatusText, held.Status)
        );
        Assert.Equal(
            [cancelled],
            await read.TrackedOrders.Where(TrackedOrder.InDhlConflict).Select(o => o.Id).ToListAsync()
        );
    }

    /// <summary>The domain can be skipped by a script; the table cannot.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesDhlsFieldsWithoutTheirParcel()
    {
        var tenant = FakeCurrentUser.ATenant();
        var (order, _) = await TiedAsync(tenant, 1);
        var parcel = await SaveParcelAsync(tenant, Guid.NewGuid().ToString("N")[..12]);
        int plain;
        await using (var db = fixture.CreateContext(tenant))
        {
            var typed = Typed(2);
            db.TrackedOrders.Add(typed);
            await db.SaveChangesAsync();
            plain = typed.Id;
        }

        Assert.Contains(
            "CK_TrackedOrders_DhlParcel",
            (await RefusedAsync(tenant, $"UPDATE TrackedOrders SET CarrierStep = 1 WHERE Id = {Id(plain)}"))?.Message
        );
        Assert.Contains(
            "CK_TrackedOrders_DhlParcel",
            (
                await RefusedAsync(
                    tenant,
                    $"UPDATE TrackedOrders SET DhlParcelId = {Id(parcel)} WHERE Id = {Id(plain)}"
                )
            )?.Message
        );
        Assert.Contains(
            "CK_TrackedOrders_DhlParcel",
            (
                await RefusedAsync(tenant, $"UPDATE TrackedOrders SET TrackingNumber = NULL WHERE Id = {Id(order)}")
            )?.Message
        );
        Assert.Contains(
            "CK_TrackedOrders_DhlParcel",
            (await RefusedAsync(tenant, $"UPDATE TrackedOrders SET DhlParcelId = NULL WHERE Id = {Id(order)}"))?.Message
        );
    }

    /// <summary>The reference is the pair: an order cannot hold another tenant's parcel, and a held parcel stays.</summary>
    [RequiresDockerFact]
    public async Task TheTable_HoldsTheParcelToItsTenant_AndToItsOrders()
    {
        var tenant = FakeCurrentUser.ATenant();
        var (order, parcel) = await TiedAsync(tenant, 1);
        var others = await SaveParcelAsync(FakeCurrentUser.ATenant(), Guid.NewGuid().ToString("N")[..12]);

        Assert.Contains(
            "FK_TrackedOrders_DhlParcels_TenantId_DhlParcelId",
            (
                await RefusedAsync(
                    tenant,
                    $"UPDATE TrackedOrders SET DhlParcelId = {Id(others)} WHERE Id = {Id(order)}"
                )
            )?.Message
        );
        Assert.Contains(
            "FK_TrackedOrders_DhlParcels_TenantId_DhlParcelId",
            (await RefusedAsync(tenant, $"DELETE FROM DhlParcels WHERE Id = {Id(parcel)}"))?.Message
        );
    }

    /// <summary>
    /// The parcel's own rules at the table: a tracking number, and a wait beside an order exactly when its reason names
    /// one — what the domain holds (<see cref="DhlParcel.From"/>, <see cref="DhlParcel.Wait"/>), against a script.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesAParcelWithoutANumber_AndAWaitAgainstItsReason()
    {
        var tenant = FakeCurrentUser.ATenant();
        var parcel = Id(await SaveParcelAsync(tenant, Guid.NewGuid().ToString("N")[..12]));

        Assert.Contains(
            "CK_DhlParcels_TrackingNumber",
            (await RefusedAsync(tenant, $"UPDATE DhlParcels SET TrackingNumber = N'' WHERE Id = {parcel}"))?.Message
        );
        foreach (
            var wrong in new[]
            {
                "WaitReason = 1, WaitOrderId = 7",
                "WaitReason = 2",
                "WaitReason = 3",
                "WaitReason = 4, WaitOrderId = 7",
                // Set aside by a person (Dismissed): beside no order, like an untie.
                "WaitReason = 5, WaitOrderId = 7",
                "WaitOrderId = 7",
            }
        )
            Assert.Contains(
                "CK_DhlParcels_Wait",
                (await RefusedAsync(tenant, $"UPDATE DhlParcels SET {wrong} WHERE Id = {parcel}"))?.Message
            );
        foreach (
            var right in new[]
            {
                "WaitReason = 1, WaitOrderId = NULL",
                "WaitReason = 3, WaitOrderId = 7",
                "WaitReason = 4, WaitOrderId = NULL",
                "WaitReason = 5, WaitOrderId = NULL",
                "WaitReason = NULL, WaitOrderId = NULL",
            }
        )
            Assert.Null(await RefusedAsync(tenant, $"UPDATE DhlParcels SET {right} WHERE Id = {parcel}"));
    }

    /// <summary>
    /// An upload's journal line covers both ends of its report's days, the first on or before the last — or neither, for
    /// a file that named none: the table holds what <see cref="DhlReportRange"/> does.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheUploadsTable_RefusesHalfARange_AndABackwardOne()
    {
        var tenant = FakeCurrentUser.ATenant();
        int id;
        await using (var db = fixture.CreateContext(tenant))
        {
            var upload = DhlUpload.Record(
                "GonderiTakip.xls",
                1,
                0,
                0,
                0,
                [],
                new DateOnly(2026, 10, 15),
                DhlReportRange.Between(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 2))
            );
            db.DhlUploads.Add(upload);
            await db.SaveChangesAsync();
            id = upload.Id;
        }

        foreach (
            var wrong in new[]
            {
                "RangeFrom = NULL",
                "RangeTo = NULL",
                "RangeFrom = '2026-11-03', RangeTo = '2026-11-02'",
            }
        )
            Assert.Contains(
                "CK_DhlUploads_Range",
                (await RefusedAsync(tenant, $"UPDATE DhlUploads SET {wrong} WHERE Id = {Id(id)}"))?.Message
            );
        foreach (
            var right in new[]
            {
                "RangeFrom = '2026-11-02', RangeTo = '2026-11-02'",
                "RangeFrom = NULL, RangeTo = NULL",
            }
        )
            Assert.Null(await RefusedAsync(tenant, $"UPDATE DhlUploads SET {right} WHERE Id = {Id(id)}"));
    }

    /// <summary>A parcel's search key is the table's to hold too: never left out.</summary>
    [RequiresDockerFact]
    public async Task TheParcelsTable_RefusesAParcelWithoutItsSearchKey()
    {
        var tenant = FakeCurrentUser.ATenant();
        var parcel = Id(await SaveParcelAsync(tenant, Guid.NewGuid().ToString("N")[..12]));

        Assert.NotNull(await RefusedAsync(tenant, $"UPDATE DhlParcels SET SearchKey = NULL WHERE Id = {parcel}"));
    }

    /// <summary>One parcel per tracking number in a tenant; another tenant's parcel of the same number is its own.</summary>
    [RequiresDockerFact]
    public async Task ATrackingNumber_IsOneParcelPerTenant()
    {
        var number = Guid.NewGuid().ToString("N")[..12];
        var tenant = FakeCurrentUser.ATenant();
        await SaveParcelAsync(tenant, number);
        await SaveParcelAsync(FakeCurrentUser.ATenant(), number);

        var twice = await Record.ExceptionAsync(() => SaveParcelAsync(tenant, number));

        Assert.Contains("IX_DhlParcels_TenantId_TrackingNumber", twice?.InnerException?.Message);
    }
}

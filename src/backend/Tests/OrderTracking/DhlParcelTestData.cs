using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Parcels and WhatsApp orders as the Kargolar page's tests seed them, and the seeding itself. Every name, number and
/// city here is invented.
/// </summary>
internal static class DhlParcelTestData
{
    public static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly ShipDay = new(2026, 10, 28);

    /// <summary>A parcel as DHL's row has it, still on its way.</summary>
    public static DhlParcelData Data(
        string number,
        DateOnly shippedOn,
        string name,
        string city,
        decimal amount,
        string? reference = "RF1",
        string sentence = "Alıcı Adresine Yönlendirildi",
        string shortWord = "Kuryede"
    ) => new(number, shippedOn, reference, name, city, amount, sentence, shortWord, null, null, null, "SUBE.NET");

    /// <summary>A parcel waiting for a person, for no order having fitted.</summary>
    public static DhlParcel Waiting(
        string number,
        DateOnly shippedOn,
        string name = "ZEYNEP ARSLAN",
        string city = "AFYON",
        decimal amount = 1500m,
        string sentence = "Alıcı Adresine Yönlendirildi",
        string shortWord = "Kuryede"
    )
    {
        var parcel = DhlParcel.From(Data(number, shippedOn, name, city, amount, "RF1", sentence, shortWord), Now).Value;
        parcel.Wait(DhlWaitReason.NoOrder, null);
        return parcel;
    }

    public static TrackedOrder WhatsApp(
        int number,
        string name,
        string city,
        decimal price,
        DateOnly orderedOn,
        OrderPaymentMethod method = OrderPaymentMethod.CashOnDelivery,
        decimal? remainingCollection = null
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
                Now,
                remainingCollection: remainingCollection
            )
            .Value;

    /// <summary>What ikas says of a web order: the tracking number it wrote on it, or none.</summary>
    public static ChannelOrder WebSource(
        string ikasNumber,
        string? trackingNumber = null,
        OrderPaymentMethod method = OrderPaymentMethod.CreditCard
    ) =>
        new(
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
            method,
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
        );

    /// <summary>A web order read from ikas.</summary>
    public static TrackedOrder Web(
        int number,
        string ikasNumber,
        OrderPaymentMethod method = OrderPaymentMethod.CreditCard
    ) => TrackedOrder.Import(number, WebSource(ikasNumber, null, method), Now);

    /// <summary>A tenant of its own with DHL's export turned on, or off.</summary>
    public static async Task<FakeCurrentUser> ATenantAsync(SqlServerFixture fixture, bool dhlOn = true)
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(db, Now, CancellationToken.None);
        settings.SetDhlExport(dhlOn);
        await db.SaveChangesAsync();
        return tenant;
    }

    public static async Task<int[]> SeedOrdersAsync(
        SqlServerFixture fixture,
        FakeCurrentUser tenant,
        params TrackedOrder[] orders
    )
    {
        await using var db = fixture.CreateContext(tenant);
        db.TrackedOrders.AddRange(orders);
        await db.SaveChangesAsync();
        return [.. orders.Select(o => o.Id)];
    }

    public static async Task<int[]> SeedParcelsAsync(
        SqlServerFixture fixture,
        FakeCurrentUser tenant,
        params DhlParcel[] parcels
    )
    {
        await using var db = fixture.CreateContext(tenant);
        db.DhlParcels.AddRange(parcels);
        await db.SaveChangesAsync();
        return [.. parcels.Select(p => p.Id)];
    }

    /// <summary>Ties an already-saved parcel to already-saved orders, as an upload would have.</summary>
    public static async Task SeedTieAsync(
        SqlServerFixture fixture,
        FakeCurrentUser tenant,
        int parcelId,
        params int[] orderIds
    )
    {
        await using var db = fixture.CreateContext(tenant);
        var parcel = await db.DhlParcels.FindAsync(parcelId);
        foreach (var order in await db.TrackedOrders.Where(o => orderIds.Contains(o.Id)).ToListAsync())
            Assert.True(order.TakeDhlParcel(parcelId, DhlParcelStates.Of(parcel!), Now).IsSuccess);
        parcel!.Tied();
        await db.SaveChangesAsync();
    }

    public static async Task<TrackedOrder> OrderAsync(SqlServerFixture fixture, FakeCurrentUser tenant, int id)
    {
        await using var db = fixture.CreateContext(tenant);
        return await db.TrackedOrders.AsNoTracking().SingleAsync(o => o.Id == id);
    }

    public static async Task<DhlParcel> ParcelAsync(SqlServerFixture fixture, FakeCurrentUser tenant, int id)
    {
        await using var db = fixture.CreateContext(tenant);
        return await db.DhlParcels.AsNoTracking().SingleAsync(p => p.Id == id);
    }
}

/// <summary>A lock that never waits: for the test that stands in for a write the lock would have kept out.</summary>
internal sealed class NoDhlWriteLock : IDhlWriteLock
{
    public Task<bool> TryTakeAsync(CancellationToken cancellationToken) => Task.FromResult(true);
}

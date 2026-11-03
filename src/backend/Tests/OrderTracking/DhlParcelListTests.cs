using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcelSuggestions;
using KuyumSmart.Application.OrderTracking.Dhl.GetLastDhlUpload;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static KuyumSmart.Tests.OrderTracking.DhlParcelTestData;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The Kargolar page's reads against a real database: the waiting parcels newest first with their best suggestion, a
/// parcel's ranked suggestions, the last upload's summary — all refused while the switch is off, and never reaching
/// another tenant's parcels. Every name, number and city here is invented.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DhlParcelListTests(SqlServerFixture fixture)
{
    private async Task<Result<PaginatedList<DhlParcelListItemDto>>> ListAsync(
        FakeCurrentUser tenant,
        GetDhlParcelsQuery? query = null
    )
    {
        await using var db = fixture.CreateContext(tenant);
        return await new GetDhlParcelsQueryHandler(db).Handle(
            query ?? new GetDhlParcelsQuery(),
            CancellationToken.None
        );
    }

    private async Task<IReadOnlyList<DhlParcelListItemDto>> ListedAsync(
        FakeCurrentUser tenant,
        GetDhlParcelsQuery? query = null
    )
    {
        var result = await ListAsync(tenant, query);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return [.. result.Value.Items];
    }

    [RequiresDockerFact]
    public async Task TheWaitingList_HoldsOnlyUntiedParcels_NewestFirst()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000001", ShipDay.AddDays(-2), name: "ALİ VELİ", city: "VAN", amount: 10m),
            Waiting("100000000002", ShipDay, name: "KİMSE YOK", city: "VAN", amount: 20m),
            Waiting("100000000003", ShipDay.AddDays(-1), name: "ELİF DOĞAN", city: "BURSA", amount: 900m)
        );
        await SeedTieAsync(fixture, tenant, ids[2], order);

        var waiting = await ListedAsync(tenant);

        Assert.Equal([ids[1], ids[0]], waiting.Select(p => p.Id));
        Assert.All(waiting, p => Assert.Empty(p.OrderIds));
        Assert.All(waiting, p => Assert.Equal((DhlWaitReason?)DhlWaitReason.NoOrder, p.WaitReason));
        var first = waiting[0];
        Assert.Equal(
            ("100000000002", ShipDay, "KİMSE YOK", "VAN", 20m),
            (first.TrackingNumber, first.ShippedOn, first.RecipientName, first.City, first.DoorAmount)
        );
        Assert.Equal((CarrierStep.OutForDelivery, "Alıcı Adresine Yönlendirildi"), (first.Step, first.StatusText));
    }

    /// <summary>
    /// A request that does not say <c>Waiting</c> reaches the handler with it null — binding assigns null to a parameter the
    /// client left out, whatever default the property carries — and gets the waiting list.
    /// </summary>
    [RequiresDockerFact]
    public async Task ARequestThatDoesNotSayWaiting_GetsTheWaitingList()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000022", ShipDay, "KİMSE YOK", "VAN", 20m),
            Waiting("100000000023", ShipDay, "ELİF DOĞAN", "BURSA", 900m)
        );
        await SeedTieAsync(fixture, tenant, ids[1], order);

        var unsaid = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = null });
        var tied = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false });

        Assert.Equal([ids[0]], unsaid.Select(p => p.Id));
        Assert.Equal([ids[1]], tied.Select(p => p.Id));
    }

    [RequiresDockerFact]
    public async Task TheTiedList_CarriesEachParcelsOrders()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Elif Doğan", "Bursa", 600m, ShipDay.AddDays(-3))
        );
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000004", ShipDay, "ELİF DOĞAN", "BURSA", 1500m)
        );
        await SeedTieAsync(fixture, tenant, ids[0], orders);

        var tied = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false });

        var parcel = Assert.Single(tied);
        Assert.Equal(orders.Order(), parcel.OrderIds.Order());
        Assert.Null(parcel.WaitReason);
        Assert.Null(parcel.Best);
        Assert.Empty(await ListedAsync(tenant));
    }

    [RequiresDockerFact]
    public async Task TheList_FiltersByStep_AndByShipDay()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000005", ShipDay.AddDays(-5), sentence: "Teslim Edilemedi", shortWord: "Devir"),
            Waiting("100000000006", ShipDay.AddDays(-3), sentence: "Geri Geliyor", shortWord: "İade"),
            Waiting("100000000007", ShipDay, sentence: "Teslim Edilemedi", shortWord: "Devir")
        );

        var undelivered = await ListedAsync(tenant, new GetDhlParcelsQuery { Steps = [CarrierStep.Undelivered] });
        Assert.Equal([ids[2], ids[0]], undelivered.Select(p => p.Id));

        var both = await ListedAsync(
            tenant,
            new GetDhlParcelsQuery { Steps = [CarrierStep.Undelivered, CarrierStep.ComingBack] }
        );
        Assert.Equal(3, both.Count);

        var window = await ListedAsync(
            tenant,
            new GetDhlParcelsQuery { From = ShipDay.AddDays(-4), To = ShipDay.AddDays(-1) }
        );
        Assert.Equal([ids[1]], window.Select(p => p.Id));
    }

    [RequiresDockerFact]
    public async Task TheList_SortsByShipDay_EitherWay()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000008", ShipDay.AddDays(-2)),
            Waiting("100000000009", ShipDay)
        );

        var oldestFirst = await ListedAsync(tenant, new GetDhlParcelsQuery { OrderBy = "shippedOn" });

        Assert.Equal([ids[0], ids[1]], oldestFirst.Select(p => p.Id));
        Assert.Contains(GetDhlParcelsQuery.Sorts.All, c => c.Name == "shippedOn");
    }

    [RequiresDockerFact]
    public async Task AWaitingParcel_CarriesItsBestSuggestion()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            // The one that agrees on everything, and an order of someone else.
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Elif Doğan", "Bursa", 700m, ShipDay.AddDays(-3))
        );
        await SeedParcelsAsync(fixture, tenant, Waiting("100000000010", ShipDay, "ARSLAN ZEYNEP", "AFYON", 1500m));

        var parcel = Assert.Single(await ListedAsync(tenant));

        var best = Assert.IsType<DhlSuggestionDto>(parcel.Best);
        var suggested = Assert.Single(best.Orders);
        Assert.Equal(orders[0], suggested.Id);
        Assert.Equal(
            (1, "Zeynep Arslan", "Afyonkarahisar", ShipDay.AddDays(-3)),
            (suggested.Number, suggested.CustomerName, suggested.City, suggested.OrderedOn)
        );
        Assert.Equal(
            (OrderChannel.WhatsApp, (OrderPaymentMethod?)OrderPaymentMethod.CashOnDelivery, (decimal?)1500m, 1500m),
            (suggested.Channel, suggested.PaymentMethod, suggested.ExpectedDoorAmount, suggested.Total)
        );
        Assert.Equal(
            (NameAgreement.Same, true, true, 1500m),
            (best.Name, best.CityAgrees, best.AmountAgrees, best.OrdersAmount)
        );
    }

    [RequiresDockerFact]
    public async Task AParcelNothingFits_HasNoBest()
    {
        var tenant = await ATenantAsync(fixture);
        await SeedOrdersAsync(fixture, tenant, WhatsApp(1, "Elif Doğan", "Bursa", 700m, ShipDay.AddDays(-3)));
        await SeedParcelsAsync(fixture, tenant, Waiting("100000000011", ShipDay, "KİMSE YOK", "VAN", 5m));

        Assert.Null(Assert.Single(await ListedAsync(tenant)).Best);
    }

    [RequiresDockerFact]
    public async Task Suggestions_LeaveOutCancelledOrders_OrdersWithAParcel_AndTheTooOld()
    {
        var tenant = await ATenantAsync(fixture);
        var cancelled = WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3));
        Assert.True(cancelled.Cancel(Now, "Müşteri vazgeçti").IsSuccess);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            cancelled,
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            // Placed after the parcel left, and long before it.
            WhatsApp(3, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(1)),
            WhatsApp(4, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-200))
        );
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000012", ShipDay, "ZEYNEP ARSLAN", "AFYON", 1500m),
            Waiting("100000000013", ShipDay.AddDays(-9), "BAŞKA BİRİ", "VAN", 1m)
        );
        // The second order holds another parcel already.
        await SeedTieAsync(fixture, tenant, ids[1], orders[1]);

        var parcel = (await ListedAsync(tenant)).Single();

        // The only parcel waiting is the first; the one fitting order is tied elsewhere, the rest are refused.
        Assert.Equal(ids[0], parcel.Id);
        Assert.Null(parcel.Best);
    }

    [RequiresDockerFact]
    public async Task TheListReadsItsCandidatesOnce_NotPerParcel()
    {
        async Task<int> CommandsForAsync(int parcels)
        {
            var seedTenant = await ATenantAsync(fixture);
            await SeedOrdersAsync(
                fixture,
                seedTenant,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            );
            await SeedParcelsAsync(
                fixture,
                seedTenant,
                [
                    .. Enumerable
                        .Range(0, parcels)
                        .Select(i =>
                            Waiting($"2000000000{i:00}", ShipDay.AddDays(-i), "ARSLAN ZEYNEP", "AFYON", 1500m)
                        ),
                ]
            );
            var counter = new CommandCounter();
            await using var db = fixture.CreateContext(seedTenant, counter);
            var result = await new GetDhlParcelsQueryHandler(db).Handle(
                new GetDhlParcelsQuery(),
                CancellationToken.None
            );
            Assert.Equal(parcels, result.Value.Items.Count);
            return counter.Count;
        }

        Assert.Equal(await CommandsForAsync(1), await CommandsForAsync(9));
    }

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            CommandEventData eventData,
            InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Count++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [RequiresDockerFact]
    public async Task AWaitNote_NamesItsOrdersNumber_AndToleratesOneThatIsGone()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(7, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var held = Waiting("100000000014", ShipDay);
        held.Wait(DhlWaitReason.OrderHasParcel, order);
        var gone = Waiting("100000000015", ShipDay.AddDays(-1));
        gone.Wait(DhlWaitReason.OrderHasOtherNumber, 999_999);
        var ids = await SeedParcelsAsync(fixture, tenant, held, gone);

        var waiting = (await ListedAsync(tenant)).ToDictionary(p => p.Id);

        Assert.Equal((DhlWaitReason?)DhlWaitReason.OrderHasParcel, waiting[ids[0]].WaitReason);
        Assert.Equal(7, waiting[ids[0]].WaitOrderNumber);
        Assert.Equal((DhlWaitReason?)DhlWaitReason.OrderHasOtherNumber, waiting[ids[1]].WaitReason);
        Assert.Null(waiting[ids[1]].WaitOrderNumber);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsParcels_AreNotListed()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        await SeedParcelsAsync(fixture, theirs, Waiting("100000000016", ShipDay));

        Assert.Empty(await ListedAsync(mine));
        Assert.Single(await ListedAsync(theirs));
    }

    // ─── One parcel's suggestions ──────────────────────────────────────────

    private async Task<Result<IReadOnlyList<DhlSuggestionDto>>> SuggestionsAsync(FakeCurrentUser tenant, int parcelId)
    {
        await using var db = fixture.CreateContext(tenant);
        return await new GetDhlParcelSuggestionsQueryHandler(db).Handle(
            new GetDhlParcelSuggestionsQuery(parcelId),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task ASuggestion_ListIsRanked_AtMostTen_AndMayBeTwoOrdersOfOneCustomer()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            // 1000 + 500 = DHL's 1500: the pair of one customer.
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1000m, ShipDay.AddDays(-4)),
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 500m, ShipDay.AddDays(-3)),
            // Only the name agrees.
            WhatsApp(3, "Zeynep Arslan", "Bursa", 200m, ShipDay.AddDays(-2))
        );
        var parcel = (
            await SeedParcelsAsync(fixture, tenant, Waiting("100000000017", ShipDay, "ZEYNEP ARSLAN", "AFYON", 1500m))
        )[0];

        var result = await SuggestionsAsync(tenant, parcel);

        Assert.True(result.IsSuccess);
        var first = result.Value[0];
        Assert.Equal([orders[0], orders[1]], first.Orders.Select(o => o.Id).Order());
        Assert.Equal(
            (NameAgreement.Same, true, true, 1500m),
            (first.Name, first.CityAgrees, first.AmountAgrees, first.OrdersAmount)
        );
        Assert.True(result.Value.Count <= 10);
        Assert.Contains(result.Value, s => s.Orders is [{ } only] && only.Id == orders[2]);
    }

    [RequiresDockerFact]
    public async Task ATenantsSuggestions_NeverReachAnotherTenantsOrders()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        await SeedOrdersAsync(
            fixture,
            theirs,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
        );
        var parcel = (
            await SeedParcelsAsync(fixture, mine, Waiting("100000000018", ShipDay, "ZEYNEP ARSLAN", "AFYON", 1500m))
        )[0];

        Assert.Empty((await SuggestionsAsync(mine, parcel)).Value);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsParcel_IsNotFound()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        var parcel = (await SeedParcelsAsync(fixture, theirs, Waiting("100000000019", ShipDay)))[0];

        var result = await SuggestionsAsync(mine, parcel);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.DhlParcelNotFound, result.Error);
    }

    // ─── The last upload ───────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task TheLastUpload_IsTheNewest_OrNullBeforeAny()
    {
        var tenant = await ATenantAsync(fixture);
        async Task<Result<DhlUploadDto?>> LastAsync()
        {
            await using var db = fixture.CreateContext(tenant);
            return await new GetLastDhlUploadQueryHandler(db).Handle(
                new GetLastDhlUploadQuery(),
                CancellationToken.None
            );
        }

        var before = await LastAsync();
        Assert.True(before.IsSuccess);
        Assert.Null(before.Value);

        await using (var db = fixture.CreateContext(tenant))
        {
            db.DhlUploads.Add(DhlUpload.Record("eski.xls", 1, 0, 0, 0, [], new DateOnly(2026, 10, 15)));
            await db.SaveChangesAsync();
            db.DhlUploads.Add(DhlUpload.Record("yeni.xls", 2, 3, 4, 5, ["100000000020"], new DateOnly(2026, 10, 15)));
            await db.SaveChangesAsync();
        }

        var last = (await LastAsync()).Value!;
        Assert.Equal("yeni.xls", last.FileName);
        Assert.Equal(
            (15, 2, 3, 4, 5, 1),
            (last.Rows, last.Tied, last.Updated, last.Waiting, last.Skipped, last.Unreadable)
        );
        Assert.Equal(new DateOnly(2026, 10, 15), last.LastRefusedShipDay);
        var unread = Assert.Single(last.UnreadRows);
        Assert.Equal(("100000000020", null, null), (unread.TrackingNumber, unread.RowNumber, unread.Reason));
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsUpload_IsNotMine()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        await using (var db = fixture.CreateContext(theirs))
        {
            db.DhlUploads.Add(DhlUpload.Record("theirs.xls", 1, 0, 0, 0, [], new DateOnly(2026, 10, 15)));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(mine);
        var result = await new GetLastDhlUploadQueryHandler(read).Handle(
            new GetLastDhlUploadQuery(),
            CancellationToken.None
        );

        Assert.Null(result.Value);
    }

    // ─── The switch ────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task EveryRead_IsRefused_WhileTheSwitchIsOff()
    {
        var tenant = await ATenantAsync(fixture, dhlOn: false);
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000021", ShipDay)))[0];
        await using var db = fixture.CreateContext(tenant);

        var list = await new GetDhlParcelsQueryHandler(db).Handle(new GetDhlParcelsQuery(), CancellationToken.None);
        var suggestions = await new GetDhlParcelSuggestionsQueryHandler(db).Handle(
            new GetDhlParcelSuggestionsQuery(parcel),
            CancellationToken.None
        );
        var last = await new GetLastDhlUploadQueryHandler(db).Handle(
            new GetLastDhlUploadQuery(),
            CancellationToken.None
        );

        Assert.Equal(OrderTrackingErrors.DhlOff, list.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, suggestions.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, last.Error);
    }
}

using ClosedXML.Excel;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.ExportDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlCounts;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcelSuggestions;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlUploads;
using KuyumSmart.Application.OrderTracking.Dhl.GetLastDhlUpload;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static KuyumSmart.Tests.OrderTracking.DhlParcelTestData;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The Kargolar page's reads against a real database: the waiting parcels newest first with their best suggestion, its
/// filters, sorts and Excel, a parcel's ranked suggestions, the last upload's summary, the upload journal and the counts
/// over the list — all refused while the switch is off, and never reaching another tenant's parcels. Every name, number
/// and city here is invented.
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
        Assert.All(waiting, p => Assert.Empty(p.Orders));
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

    /// <summary>A tied parcel's orders by id and number, lowest number first: "#41 · #42", each opening its order.</summary>
    [RequiresDockerFact]
    public async Task TheTiedList_CarriesEachParcelsOrders()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(42, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)),
            WhatsApp(41, "Elif Doğan", "Bursa", 600m, ShipDay.AddDays(-3))
        );
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000004", ShipDay, "ELİF DOĞAN", "BURSA", 1500m)
        );
        await SeedTieAsync(fixture, tenant, ids[0], orders);

        var tied = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false });

        var parcel = Assert.Single(tied);
        Assert.Equal(
            [new DhlTiedOrderDto(orders[1], 41, 600m), new DhlTiedOrderDto(orders[0], 42, 900m)],
            parcel.Orders
        );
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
    public async Task TheList_SortsByRecipient_AndByDoorAmount()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000030", ShipDay, "ZERRİN ÖZ", "VAN", 10m),
            Waiting("100000000031", ShipDay, "AYLA EK", "VAN", 3000m),
            Waiting("100000000032", ShipDay, "MERAL SU", "VAN", 0m)
        );

        var byName = await ListedAsync(tenant, new GetDhlParcelsQuery { OrderBy = "recipientName" });
        var byAmount = await ListedAsync(tenant, new GetDhlParcelsQuery { OrderBy = "doorAmount desc" });

        Assert.Equal([ids[1], ids[2], ids[0]], byName.Select(p => p.Id));
        Assert.Equal([ids[1], ids[0], ids[2]], byAmount.Select(p => p.Id));
    }

    /// <summary>
    /// One box for the recipient, the tracking number's end and the province — a name typed with or without its marks,
    /// in any case — and never a match across the name's end and the province's start.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSearch_FindsTheRecipient_TheNumbersEnd_AndTheProvince()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000007044", ShipDay, "HANDE KARACA", "GAZİANTEP", 2000m),
            Waiting("100000004780", ShipDay, "NİHAN MERT", "MUĞLA", 1500m),
            Waiting("100000006485", ShipDay, "SEDA IŞIKÇI", "KONYA", 0m)
        );

        async Task<int[]> FoundAsync(string term) =>
            [.. (await ListedAsync(tenant, new GetDhlParcelsQuery { SearchTerm = term })).Select(p => p.Id).Order()];

        Assert.Equal([ids[0]], await FoundAsync("hande kar"));
        Assert.Equal([ids[0]], await FoundAsync("Hande Karaca"));
        Assert.Equal([ids[2]], await FoundAsync("ışıkçı"));
        Assert.Equal([ids[2]], await FoundAsync("isikci"));
        Assert.Equal([ids[1]], await FoundAsync("mugla"));
        Assert.Equal([ids[1]], await FoundAsync("4780"));
        Assert.Equal([ids[1]], await FoundAsync(" …4780 "));
        // The number's end, not its middle: "0000" sits inside every one of them.
        Assert.Empty(await FoundAsync("0000"));
        // "mert" ends the name and "mugla" starts the province: "mertmugla" is neither.
        Assert.Empty(await FoundAsync("mert|mugla"));
        Assert.Equal(ids.Order(), await FoundAsync("  "));
    }

    /// <summary>
    /// A search runs only where the tab's index answers it: in the statement that pages the parcels' ids (and its count),
    /// never in one that reads whole rows — those SQL Server answered by scanning every tenant's parcels. The page's rows
    /// come after, by id, in the list's order.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASearch_ReadsOnlyIdsFromTheIndex_AndThePageByItsIds()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000110", ShipDay.AddDays(-1), "HANDE KARACA", "GAZİANTEP", 2000m),
            Waiting("100000000111", ShipDay, "HANDE KAYA", "VAN", 10m),
            Waiting("100000000112", ShipDay, "NİHAN MERT", "MUĞLA", 1500m)
        );
        var spy = new StatementSpy();
        await using var db = fixture.CreateContext(tenant, spy);

        var result = await new GetDhlParcelsQueryHandler(db).Handle(
            new GetDhlParcelsQuery { SearchTerm = "hande" },
            CancellationToken.None
        );

        Assert.Equal([ids[1], ids[0]], result.Value.Items.Select(p => p.Id));
        var searches = spy.Sent.Where(s => s.Sql.Contains("[SearchKey] LIKE", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(searches);
        Assert.All(searches, s => Assert.DoesNotContain("[StatusText]", s.Sql));
    }

    [RequiresDockerFact]
    public async Task TheList_FiltersByWhyAParcelWaits()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(7, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var hasParcel = Waiting("100000000040", ShipDay);
        hasParcel.Wait(DhlWaitReason.OrderHasParcel, order);
        var untied = Waiting("100000000041", ShipDay);
        untied.Untied();
        var ids = await SeedParcelsAsync(fixture, tenant, Waiting("100000000042", ShipDay), hasParcel, untied);

        var byHand = await ListedAsync(tenant, new GetDhlParcelsQuery { WaitReasons = [DhlWaitReason.UntiedByHand] });
        var either = await ListedAsync(
            tenant,
            new GetDhlParcelsQuery { WaitReasons = [DhlWaitReason.NoOrder, DhlWaitReason.OrderHasParcel] }
        );

        Assert.Equal([ids[2]], byHand.Select(p => p.Id));
        Assert.Equal([ids[0], ids[1]], either.Select(p => p.Id).Order());
    }

    /// <summary>The province as the panel names it finds DHL's own spelling of it: "Afyonkarahisar" is DHL's "AFYON".</summary>
    [RequiresDockerFact]
    public async Task TheList_FiltersByProvince_InDhlsSpellingOfIt()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000050", ShipDay, city: "AFYON"),
            Waiting("100000000051", ShipDay, city: "AFYONKARAHİSAR"),
            Waiting("100000000052", ShipDay, city: "VAN")
        );

        var afyon = await ListedAsync(tenant, new GetDhlParcelsQuery { City = "Afyonkarahisar" });
        var nowhere = await ListedAsync(tenant, new GetDhlParcelsQuery { City = "Rize" });

        Assert.Equal([ids[0], ids[1]], afyon.Select(p => p.Id).Order());
        Assert.Empty(nowhere);
    }

    [RequiresDockerFact]
    public async Task TheList_FiltersByWhetherDhlCollectsAtTheDoor()
    {
        var tenant = await ATenantAsync(fixture);
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000060", ShipDay, amount: 1500m),
            Waiting("100000000061", ShipDay, amount: 0m)
        );

        var collects = await ListedAsync(tenant, new GetDhlParcelsQuery { HasDoorAmount = true });
        var nothing = await ListedAsync(tenant, new GetDhlParcelsQuery { HasDoorAmount = false });

        Assert.Equal([ids[0]], collects.Select(p => p.Id));
        Assert.Equal([ids[1]], nothing.Select(p => p.Id));
    }

    // ─── The door gap of a tied parcel ─────────────────────────────────────

    /// <summary>
    /// Five tied parcels and a waiting one, each a case of what the orders expect at the door against what DHL collected:
    /// cash on delivery with nothing collected (a gap), a card paid ahead with nothing collected (none), two orders of one
    /// box that add up (none) and that do not (a gap), and an order that says nothing of its door (nothing to compare).
    /// </summary>
    private async Task<DoorGapCases> SeedDoorGapsAsync(FakeCurrentUser tenant)
    {
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Merve İyitaşçılar", "Konya", 1259m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3), OrderPaymentMethod.CreditCard),
            WhatsApp(3, "Ayla Su", "Van", 900m, ShipDay.AddDays(-3)),
            WhatsApp(4, "Ayla Su", "Van", 600m, ShipDay.AddDays(-3)),
            WhatsApp(5, "Burak Ay", "Rize", 800m, ShipDay.AddDays(-3)),
            WhatsApp(6, "Burak Ay", "Rize", 400m, ShipDay.AddDays(-3)),
            WhatsApp(7, "Zerrin Öz", "Sivas", 700m, ShipDay.AddDays(-3), OrderPaymentMethod.Other)
        );
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000200", ShipDay, "MERAL İYİGÜNLER", "KONYA", 0m),
            Waiting("100000000201", ShipDay, "ELİF DOĞAN", "BURSA", 0m),
            Waiting("100000000202", ShipDay, "AYLA SU", "VAN", 1500m),
            Waiting("100000000203", ShipDay, "BURAK AY", "RİZE", 1000m),
            Waiting("100000000204", ShipDay, "ZERRİN ÖZ", "SİVAS", 0m),
            Waiting("100000000205", ShipDay, "KİMSE YOK", "VAN", 20m)
        );
        await SeedTieAsync(fixture, tenant, ids[0], orders[0]);
        await SeedTieAsync(fixture, tenant, ids[1], orders[1]);
        await SeedTieAsync(fixture, tenant, ids[2], orders[2], orders[3]);
        await SeedTieAsync(fixture, tenant, ids[3], orders[4], orders[5]);
        await SeedTieAsync(fixture, tenant, ids[4], orders[6]);
        return new DoorGapCases(orders, ids);
    }

    private sealed record DoorGapCases(int[] Orders, int[] Parcels)
    {
        public int CashNothingCollected => Parcels[0];
        public int CardPaidAhead => Parcels[1];
        public int BoxThatAddsUp => Parcels[2];
        public int BoxThatDoesNot => Parcels[3];
        public int OrderThatSaysNothing => Parcels[4];
        public int StillWaiting => Parcels[5];
    }

    /// <summary>
    /// A tied parcel says what its orders expect at the door beside what DHL collected — only when the two differ, the
    /// orders of one box summed, and never for an order that does not say how it is paid.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATiedParcel_CarriesADoorGap_OnlyWhenItsOrdersExpectAnotherAmountThanDhlCollected()
    {
        var tenant = await ATenantAsync(fixture);
        var cases = await SeedDoorGapsAsync(tenant);

        var tied = (await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false })).ToDictionary(p => p.Id);
        var waiting = Assert.Single(await ListedAsync(tenant));

        Assert.Equal(new DhlDoorGapDto(Dhl: 0m, Orders: 1259m), tied[cases.CashNothingCollected].DoorGap);
        Assert.Null(tied[cases.CardPaidAhead].DoorGap);
        Assert.Null(tied[cases.BoxThatAddsUp].DoorGap);
        Assert.Equal(new DhlDoorGapDto(Dhl: 1000m, Orders: 1200m), tied[cases.BoxThatDoesNot].DoorGap);
        Assert.Null(tied[cases.OrderThatSaysNothing].DoorGap);
        Assert.Equal((cases.StillWaiting, (DhlDoorGapDto?)null), (waiting.Id, waiting.DoorGap));
    }

    [RequiresDockerFact]
    public async Task TheTiedList_CanBeNarrowedToTheParcelsWithADoorGap()
    {
        var tenant = await ATenantAsync(fixture);
        var cases = await SeedDoorGapsAsync(tenant);

        var gapped = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false, HasDoorGap = true });
        var everyTied = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false, HasDoorGap = false });
        var onTheWaitingTab = await ListedAsync(tenant, new GetDhlParcelsQuery { HasDoorGap = true });

        Assert.Equal([cases.CashNothingCollected, cases.BoxThatDoesNot], gapped.Select(p => p.Id).Order());
        Assert.Equal(5, everyTied.Count);
        // A waiting parcel holds no order, so it has nothing to differ from.
        Assert.Empty(onTheWaitingTab);
    }

    [RequiresDockerFact]
    public async Task TheExcel_TakesTheDoorGapFilter_AsTheListDoes()
    {
        var tenant = await ATenantAsync(fixture);
        await SeedDoorGapsAsync(tenant);

        var sheet = await ExportedAsync(tenant, new ExportDhlParcelsQuery { Waiting = false, HasDoorGap = true });

        Assert.Equal(3, sheet.LastRowUsed()?.RowNumber());
        Assert.Equal(
            ["#1", "#5, #6"],
            sheet.Rows(2, 3).Select(r => r.Cell(Column(sheet, "Export.Dhl.Orders")).GetString()).Order()
        );
    }

    /// <summary>
    /// The order's drawer reads the gap of its parcel: the same figures as the list, the whole box's when the parcel holds
    /// several orders, and none for an order that holds no parcel.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnOrdersDetail_CarriesTheDoorGapOfItsParcel()
    {
        var tenant = await ATenantAsync(fixture);
        var cases = await SeedDoorGapsAsync(tenant);
        var free = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(8, "Selin Kaya", "Van", 500m, ShipDay.AddDays(-3)))
        )[0];

        async Task<DhlDoorGapDto?> GapOfAsync(int orderId)
        {
            await using var db = fixture.CreateContext(tenant);
            var detail = await new GetTrackedOrderQueryHandler(db, tenant, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrderQuery(orderId),
                CancellationToken.None
            );
            Assert.True(detail.IsSuccess);
            return detail.Value.DhlDoorGap;
        }

        Assert.Equal(new DhlDoorGapDto(0m, 1259m), await GapOfAsync(cases.Orders[0]));
        Assert.Null(await GapOfAsync(cases.Orders[1]));
        Assert.Equal(new DhlDoorGapDto(1000m, 1200m), await GapOfAsync(cases.Orders[4]));
        Assert.Equal(new DhlDoorGapDto(1000m, 1200m), await GapOfAsync(cases.Orders[5]));
        Assert.Null(await GapOfAsync(free));
    }

    /// <summary>
    /// An offer whose order a person marked shipped by hand says so — "elle Kargoda": the person tying it knows DHL's
    /// parcel will take the place of what was typed.
    /// </summary>
    [RequiresDockerFact]
    public async Task ABestSuggestion_SaysWhetherItsOrderWasShippedByHand()
    {
        var tenant = await ATenantAsync(fixture);
        var byHand = WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3));
        Assert.True(
            byHand
                .RecordShipment(
                    new OrderShipment("DHL eCommerce", null, null, ShipDay.AddDays(-1).AtTenantMidnight(), null),
                    Now
                )
                .IsSuccess
        );
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            byHand,
            WhatsApp(2, "Elif Doğan", "Bursa", 700m, ShipDay.AddDays(-3))
        );
        await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000070", ShipDay, "ZEYNEP ARSLAN", "AFYON", 1500m),
            Waiting("100000000071", ShipDay, "ELİF DOĞAN", "BURSA", 700m)
        );

        var offered = (await ListedAsync(tenant)).ToDictionary(
            p => p.TrackingNumber,
            p => Assert.Single(p.Best!.Orders)
        );

        Assert.Equal((orders[0], true), (offered["100000000070"].Id, offered["100000000070"].ShippedByHand));
        Assert.Equal((orders[1], false), (offered["100000000071"].Id, offered["100000000071"].ShippedByHand));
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
        Assert.True(cancelled.Cancel(Now, await fixture.CancelReasonAsync(tenant)).IsSuccess);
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
            db.DhlUploads.Add(Upload("eski.xls"));
            await db.SaveChangesAsync();
            db.DhlUploads.Add(
                DhlUpload.Record(
                    "yeni.xls",
                    2,
                    3,
                    4,
                    5,
                    ["100000000020"],
                    Cutoff,
                    DhlReportRange.Between(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 2))
                )
            );
            await db.SaveChangesAsync();
        }

        var last = (await LastAsync()).Value!;
        Assert.Equal("yeni.xls", last.FileName);
        Assert.Equal(
            (15, 2, 3, 4, 5, 1),
            (last.Rows, last.Tied, last.Updated, last.Waiting, last.Skipped, last.Unreadable)
        );
        Assert.Equal(Cutoff, last.LastRefusedShipDay);
        Assert.Equal(
            ((DateOnly?)new DateOnly(2026, 10, 1), (DateOnly?)new DateOnly(2026, 11, 2)),
            (last.RangeFrom, last.RangeTo)
        );
        var unread = Assert.Single(last.UnreadRows);
        Assert.Equal(("100000000020", null, null), (unread.TrackingNumber, unread.RowNumber, unread.Reason));
    }

    private static readonly DateOnly Cutoff = new(2026, 10, 15);

    /// <summary>An upload of one tied row, the report's days given or not.</summary>
    private static DhlUpload Upload(string fileName, DhlReportRange? range = null) =>
        DhlUpload.Record(fileName, 1, 0, 0, 0, [], Cutoff, range);

    [RequiresDockerFact]
    public async Task AnotherTenantsUpload_IsNotMine()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        await using (var db = fixture.CreateContext(theirs))
        {
            db.DhlUploads.Add(Upload("theirs.xls"));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(mine);
        var result = await new GetLastDhlUploadQueryHandler(read).Handle(
            new GetLastDhlUploadQuery(),
            CancellationToken.None
        );

        Assert.Null(result.Value);
    }

    // ─── The journal ───────────────────────────────────────────────────────

    private async Task<PaginatedList<DhlUploadDto>> JournalAsync(FakeCurrentUser tenant, GetDhlUploadsQuery query)
    {
        await using var db = fixture.CreateContext(tenant);
        var result = await new GetDhlUploadsQueryHandler(db).Handle(query, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    /// <summary>Every upload, newest first, a page at a time — each with the days its report covered and who sent it.</summary>
    [RequiresDockerFact]
    public async Task TheJournal_IsEveryUpload_NewestFirst_APageAtATime()
    {
        var tenant = await ATenantAsync(fixture);
        await using (var db = fixture.CreateContext(tenant))
        {
            foreach (var day in (int[])[1, 2, 3])
            {
                db.DhlUploads.Add(
                    Upload(
                        $"rapor-{day}.xls",
                        DhlReportRange.Between(new DateOnly(2026, 10, day), new DateOnly(2026, 11, day))
                    )
                );
                await db.SaveChangesAsync();
            }
            db.DhlUploads.Add(Upload("baslıksız.xls"));
            await db.SaveChangesAsync();
        }

        var first = await JournalAsync(tenant, new GetDhlUploadsQuery { PageNumber = 1, PageSize = 3 });
        var second = await JournalAsync(tenant, new GetDhlUploadsQuery { PageNumber = 2, PageSize = 3 });

        Assert.Equal(4, first.TotalCount);
        Assert.Equal(["baslıksız.xls", "rapor-3.xls", "rapor-2.xls"], first.Items.Select(u => u.FileName));
        Assert.Equal(["rapor-1.xls"], second.Items.Select(u => u.FileName));
        var newest = first.Items.ToList();
        Assert.Equal((null, null), (newest[0].RangeFrom, newest[0].RangeTo));
        Assert.Equal(
            ((DateOnly?)new DateOnly(2026, 10, 3), (DateOnly?)new DateOnly(2026, 11, 3)),
            (newest[1].RangeFrom, newest[1].RangeTo)
        );
    }

    /// <summary>The journal takes paging alone, and a page no larger than any list's.</summary>
    [RequiresDockerFact]
    public async Task TheJournal_ServesAtMostTheLargestPage()
    {
        var tenant = await ATenantAsync(fixture);

        var page = await JournalAsync(tenant, new GetDhlUploadsQuery { PageNumber = 0, PageSize = 500 });

        Assert.Equal((1, QueryParamsBase.MaxPageSize), (page.PageNumber, page.PageSize));
        Assert.False(typeof(QueryParamsBase).IsAssignableFrom(typeof(GetDhlUploadsQuery)));
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsUploads_AreNotInTheJournal()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        await using (var db = fixture.CreateContext(theirs))
        {
            db.DhlUploads.Add(Upload("theirs.xls"));
            await db.SaveChangesAsync();
        }

        Assert.Empty((await JournalAsync(mine, new GetDhlUploadsQuery())).Items);
        Assert.Single((await JournalAsync(theirs, new GetDhlUploadsQuery())).Items);
    }

    // ─── The counts over the list ──────────────────────────────────────────

    private async Task<DhlCountsDto> CountsAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        var result = await new GetDhlCountsQueryHandler(db).Handle(new GetDhlCountsQuery(), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    /// <summary>
    /// How many of the tenant's parcels wait and how many are tied — every upload's, not the last file's — and how many
    /// uploads the journal holds; another tenant's never counted.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCounts_AreTheTenantsWaitingAndTiedParcels_AndItsUploads()
    {
        var tenant = await ATenantAsync(fixture);
        var other = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000080", ShipDay),
            Waiting("100000000081", ShipDay),
            // The tied one collects what its order expects, so this tenant has no door gap to count.
            Waiting("100000000082", ShipDay, amount: 900m)
        );
        await SeedTieAsync(fixture, tenant, ids[2], order);
        await SeedParcelsAsync(fixture, other, Waiting("100000000083", ShipDay));
        await using (var db = fixture.CreateContext(tenant))
        {
            db.DhlUploads.AddRange(Upload("a.xls"), Upload("b.xls"));
            await db.SaveChangesAsync();
        }

        Assert.Equal(new DhlCountsDto(2, 1, 2, 0, 0), await CountsAsync(tenant));
        Assert.Equal(new DhlCountsDto(1, 0, 0, 0, 0), await CountsAsync(other));
    }

    /// <summary>
    /// How many tied parcels have a door gap, whatever a filter shows — the Kargolar page's chip over the Bağlı list, counted
    /// by the same rule as the list it opens (<c>HasDoorGap</c>), so the two cannot disagree.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCounts_CountTheTiedParcelsWithADoorGap_ByTheListsOwnRule()
    {
        var tenant = await ATenantAsync(fixture);
        var other = await ATenantAsync(fixture);
        await SeedDoorGapsAsync(tenant);
        await SeedDoorGapsAsync(other);

        var counts = await CountsAsync(tenant);
        var listed = await ListedAsync(tenant, new GetDhlParcelsQuery { Waiting = false, HasDoorGap = true });

        Assert.Equal((1, 5, 2), (counts.Waiting, counts.Tied, counts.DoorGaps));
        Assert.Equal(listed.Count, counts.DoorGaps);
    }

    // ─── The Excel ─────────────────────────────────────────────────────────

    private async Task<IXLWorksheet> ExportedAsync(FakeCurrentUser tenant, ExportDhlParcelsQuery query)
    {
        await using var db = fixture.CreateContext(tenant);
        var result = await new ExportDhlParcelsQueryHandler(
            db,
            new FakeLocalizer(),
            new ExcelBuilder(),
            new ExcelBuilder()
        ).Handle(query, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var book = new XLWorkbook(new MemoryStream(result.Value));
        return book.Worksheet(1);
    }

    /// <summary>The rows of the tab and filter shown, in the list's order — the waiting parcels' with why each waits.</summary>
    [RequiresDockerFact]
    public async Task TheExcel_HoldsTheTabsFilteredRows_InTheListsOrder()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(9, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000090", ShipDay.AddDays(-1), "AYLA EK", "VAN", 10m),
            Waiting("100000000091", ShipDay, "MERAL SU", "VAN", 20m),
            Waiting("100000000092", ShipDay, "ZERRİN ÖZ", "BURSA", 900m),
            Waiting("100000000093", ShipDay, "ELİF DOĞAN", "BURSA", 900m)
        );
        await SeedTieAsync(fixture, tenant, ids[3], order);

        var waitingInVan = await ExportedAsync(tenant, new ExportDhlParcelsQuery { City = "Van" });
        var tied = await ExportedAsync(tenant, new ExportDhlParcelsQuery { Waiting = false });

        Assert.Equal(3, waitingInVan.LastRowUsed()?.RowNumber());
        Assert.Equal(
            ["100000000091", "100000000090"],
            waitingInVan.Rows(2, 3).Select(r => r.Cell(Column(waitingInVan, "Export.Dhl.TrackingNumber")).GetString())
        );
        Assert.Equal(
            "Export.Dhl.WaitReason.NoOrder",
            waitingInVan.Cell(2, Column(waitingInVan, "Export.Dhl.WaitReason")).GetString()
        );
        Assert.Equal(2, tied.LastRowUsed()?.RowNumber());
        Assert.Equal("#9", tied.Cell(2, Column(tied, "Export.Dhl.Orders")).GetString());
    }

    private static int Column(IXLWorksheet sheet, string header) =>
        sheet.Row(1).CellsUsed().Single(c => c.GetString() == header).Address.ColumnNumber;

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
        var journal = await new GetDhlUploadsQueryHandler(db).Handle(new GetDhlUploadsQuery(), CancellationToken.None);
        var counts = await new GetDhlCountsQueryHandler(db).Handle(new GetDhlCountsQuery(), CancellationToken.None);
        var excel = await new ExportDhlParcelsQueryHandler(
            db,
            new FakeLocalizer(),
            new ExcelBuilder(),
            new ExcelBuilder()
        ).Handle(new ExportDhlParcelsQuery(), CancellationToken.None);

        Assert.Equal(OrderTrackingErrors.DhlOff, list.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, suggestions.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, last.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, journal.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, counts.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, excel.Error);
    }
}

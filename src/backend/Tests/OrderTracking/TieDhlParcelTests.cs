using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.TieDhlParcel;
using KuyumSmart.Application.OrderTracking.Dhl.UntieDhlParcel;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Services.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static KuyumSmart.Tests.OrderTracking.DhlParcelTestData;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A person ties a waiting parcel to its orders, and takes a wrong tie back, against a real database. The parcel and
/// its orders always agree afterwards: each order holds the parcel, or none does. Every name, number and city here is
/// invented.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TieDhlParcelTests(SqlServerFixture fixture)
{
    private async Task<Result> TieAsync(
        FakeCurrentUser tenant,
        int parcelId,
        int[] orderIds,
        bool takeAmount = false,
        IInterceptor? interceptor = null
    )
    {
        await using var db = interceptor is null
            ? fixture.CreateContext(tenant)
            : fixture.CreateContext(tenant, interceptor);
        return await new TieDhlParcelCommandHandler(db, new FixedTimeProvider(Now), new SqlDhlWriteLock(db)).Handle(
            new TieDhlParcelCommand(parcelId, orderIds, takeAmount),
            CancellationToken.None
        );
    }

    private async Task<Result> UntieAsync(FakeCurrentUser tenant, int parcelId)
    {
        await using var db = fixture.CreateContext(tenant);
        return await new UntieDhlParcelCommandHandler(db, new FixedTimeProvider(Now), new SqlDhlWriteLock(db)).Handle(
            new UntieDhlParcelCommand(parcelId),
            CancellationToken.None
        );
    }

    /// <summary>Runs <paramref name="first"/> once, just before the first save — while the command holds its transaction.</summary>
    private sealed class BeforeTheFirstSave(Func<Task> first) : SaveChangesInterceptor
    {
        private bool _ran;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_ran)
            {
                _ran = true;
                await first();
            }
            return result;
        }
    }

    [RequiresDockerFact]
    public async Task TyingTwoOrders_ShipsBoth()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1000m, ShipDay.AddDays(-4)),
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 500m, ShipDay.AddDays(-3))
        );
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000101", ShipDay, amount: 1500m)))[0];

        var tied = await TieAsync(tenant, parcel, orders);

        Assert.True(tied.IsSuccess, tied.IsFailure ? tied.Error.Code : null);
        foreach (var id in orders)
        {
            var order = await OrderAsync(fixture, tenant, id);
            Assert.Equal(
                ((int?)parcel, TrackedOrderStatus.Shipped, "100000000101", (CarrierStep?)CarrierStep.OutForDelivery),
                (order.DhlParcelId, order.Status, order.TrackingNumber, order.CarrierStep)
            );
        }
        var kept = await ParcelAsync(fixture, tenant, parcel);
        Assert.Null(kept.WaitReason);
        Assert.Null(kept.WaitOrderId);
    }

    [RequiresDockerFact]
    public async Task TyingAParcelAPersonUntied_ClearsItsWait()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(
                fixture,
                tenant,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        )[0];
        var untied = Waiting("100000000102", ShipDay);
        untied.Untied();
        var parcel = (await SeedParcelsAsync(fixture, tenant, untied))[0];

        Assert.True((await TieAsync(tenant, parcel, [order])).IsSuccess);

        Assert.Null((await ParcelAsync(fixture, tenant, parcel)).WaitReason);
    }

    [RequiresDockerFact]
    public async Task TyingWithDhlsAmount_SetsTheRemainder()
    {
        var tenant = await ATenantAsync(fixture);
        // 1500 lira of goods, 500 still to collect by the panel's reckoning — DHL collected 750.
        var order = (
            await SeedOrdersAsync(
                fixture,
                tenant,
                WhatsApp(
                    1,
                    "Zeynep Arslan",
                    "Afyonkarahisar",
                    1500m,
                    ShipDay.AddDays(-3),
                    OrderPaymentMethod.BankTransfer,
                    remainingCollection: 500m
                )
            )
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000103", ShipDay, amount: 750m)))[0];

        var tied = await TieAsync(tenant, parcel, [order], takeAmount: true);

        Assert.True(tied.IsSuccess, tied.IsFailure ? tied.Error.Code : null);
        var kept = await OrderAsync(fixture, tenant, order);
        Assert.Equal((750m, (int?)parcel), (kept.RemainingCollection, kept.DhlParcelId));
    }

    [RequiresDockerFact]
    public async Task TheAmountIsLeftAlone_UnlessAskedFor()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(
                fixture,
                tenant,
                WhatsApp(
                    1,
                    "Zeynep Arslan",
                    "Afyonkarahisar",
                    1500m,
                    ShipDay.AddDays(-3),
                    OrderPaymentMethod.BankTransfer,
                    remainingCollection: 500m
                )
            )
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000104", ShipDay, amount: 750m)))[0];

        Assert.True((await TieAsync(tenant, parcel, [order])).IsSuccess);

        Assert.Equal(500m, (await OrderAsync(fixture, tenant, order)).RemainingCollection);
    }

    [RequiresDockerFact]
    public async Task TakingTheAmount_NeedsExactlyOneBankTransferOrder_AndWritesNothingElse()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(
                2,
                "Zeynep Arslan",
                "Afyonkarahisar",
                1500m,
                ShipDay.AddDays(-3),
                OrderPaymentMethod.BankTransfer,
                remainingCollection: 0m
            ),
            WhatsApp(
                3,
                "Zeynep Arslan",
                "Afyonkarahisar",
                1500m,
                ShipDay.AddDays(-3),
                OrderPaymentMethod.BankTransfer,
                remainingCollection: 0m
            )
        );
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000105", ShipDay, amount: 750m)))[0];

        // Cash on delivery has no remainder to set; two orders have no one remainder to take it for.
        var cash = await TieAsync(tenant, parcel, [orders[0]], takeAmount: true);
        var two = await TieAsync(tenant, parcel, [orders[1], orders[2]], takeAmount: true);

        Assert.Equal(OrderTrackingErrors.DhlTakeAmountNeedsOneTransfer, cash.Error);
        Assert.Equal(OrderTrackingErrors.DhlTakeAmountNeedsOneTransfer, two.Error);
        foreach (var id in orders)
            Assert.Null((await OrderAsync(fixture, tenant, id)).DhlParcelId);
        Assert.Equal((DhlWaitReason?)DhlWaitReason.NoOrder, (await ParcelAsync(fixture, tenant, parcel)).WaitReason);
    }

    [RequiresDockerFact]
    public async Task AnAmountAboveTheTotal_IsRefused_AndNothingIsKept()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(
                fixture,
                tenant,
                WhatsApp(
                    1,
                    "Zeynep Arslan",
                    "Afyonkarahisar",
                    1000m,
                    ShipDay.AddDays(-3),
                    OrderPaymentMethod.BankTransfer,
                    remainingCollection: 0m
                )
            )
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000106", ShipDay, amount: 1200m)))[0];

        var tied = await TieAsync(tenant, parcel, [order], takeAmount: true);

        Assert.True(tied.IsFailure);
        Assert.Null((await OrderAsync(fixture, tenant, order)).DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task AnOrderHoldingAnotherParcel_CannotBeTied()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 700m, ShipDay.AddDays(-3))
        );
        var parcels = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000107", ShipDay),
            Waiting("100000000108", ShipDay)
        );
        await SeedTieAsync(fixture, tenant, parcels[0], orders[0]);

        // The free order alone would take it; with the held one beside it, neither does.
        var tied = await TieAsync(tenant, parcels[1], orders);

        Assert.Equal(OrderTrackingErrors.DhlOrderHasParcel, tied.Error);
        Assert.Equal((int?)parcels[0], (await OrderAsync(fixture, tenant, orders[0])).DhlParcelId);
        Assert.Null((await OrderAsync(fixture, tenant, orders[1])).DhlParcelId);
        Assert.Equal(
            (DhlWaitReason?)DhlWaitReason.NoOrder,
            (await ParcelAsync(fixture, tenant, parcels[1])).WaitReason
        );
    }

    /// <summary>
    /// Two people tie two parcels to one free order at the same moment. The second starts while the first holds its
    /// transaction, having read nothing yet that the first will write: without the tenant's DHL lock it reads the order
    /// free and ties it too, and one parcel ends marked tied with no order holding it. With it, the second waits for the
    /// first to commit and finds the order taken.
    /// </summary>
    [RequiresDockerFact]
    public async Task TwoTiesToOneFreeOrder_OnlyOneWins_AndNoParcelIsTiedWithoutAnOrder()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(
                fixture,
                tenant,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        )[0];
        var parcels = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000115", ShipDay),
            Waiting("100000000116", ShipDay)
        );
        Task<Result>? other = null;

        var first = await TieAsync(
            tenant,
            parcels[0],
            [order],
            interceptor: new BeforeTheFirstSave(async () =>
            {
                other = TieAsync(tenant, parcels[1], [order]);
                // Long enough for the other to have read the order, were nothing to hold it back.
                await Task.Delay(TimeSpan.FromSeconds(2));
            })
        );
        var second = await other!;

        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        Assert.Equal(OrderTrackingErrors.DhlOrderHasParcel, second.Error);
        Assert.Equal((int?)parcels[0], (await OrderAsync(fixture, tenant, order)).DhlParcelId);
        Assert.Null((await ParcelAsync(fixture, tenant, parcels[0])).WaitReason);
        Assert.Equal(
            (DhlWaitReason?)DhlWaitReason.NoOrder,
            (await ParcelAsync(fixture, tenant, parcels[1])).WaitReason
        );
    }

    /// <summary>One tenant's tie never waits for another tenant's: the lock is the tenant's.</summary>
    [RequiresDockerFact]
    public async Task ATiesLock_IsTheTenants_NotThePlatforms()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        var theirOrder = (
            await SeedOrdersAsync(fixture, theirs, WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var theirParcel = (await SeedParcelsAsync(fixture, theirs, Waiting("100000000117", ShipDay)))[0];
        var myOrder = (
            await SeedOrdersAsync(
                fixture,
                mine,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        )[0];
        var myParcel = (await SeedParcelsAsync(fixture, mine, Waiting("100000000118", ShipDay)))[0];
        Result? their = null;

        // Theirs runs to its end while mine holds its transaction: were the lock shared, it would wait out its timeout.
        var result = await TieAsync(
            mine,
            myParcel,
            [myOrder],
            interceptor: new BeforeTheFirstSave(async () => their = await TieAsync(theirs, theirParcel, [theirOrder]))
        );

        Assert.True(result.IsSuccess);
        Assert.True(their!.IsSuccess);
    }

    /// <summary>"Takes DHL's amount" is for the bank-transfer WhatsApp order, whose remainder it sets; a web order's money is ikas's.</summary>
    [RequiresDockerFact]
    public async Task TakingTheAmount_IsRefused_ForAWebBankTransferOrder()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (await SeedOrdersAsync(fixture, tenant, Web(1, "2822", OrderPaymentMethod.BankTransfer)))[0];
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000119", ShipDay, amount: 750m)))[0];

        var tied = await TieAsync(tenant, parcel, [order], takeAmount: true);

        Assert.Equal(OrderTrackingErrors.DhlTakeAmountNeedsOneTransfer, tied.Error);
        Assert.Null((await OrderAsync(fixture, tenant, order)).DhlParcelId);
    }

    /// <summary>A parcel marked tied that no order holds (its order was deleted before orders handed their parcel back) is untied for real.</summary>
    [RequiresDockerFact]
    public async Task UntyingAParcelMarkedTiedWithNoOrder_LeavesItWaitingForAPerson()
    {
        var tenant = await ATenantAsync(fixture);
        var marked = Waiting("100000000120", ShipDay);
        marked.Tied();
        var parcel = (await SeedParcelsAsync(fixture, tenant, marked))[0];

        Assert.True((await UntieAsync(tenant, parcel)).IsSuccess);

        Assert.Equal(
            (DhlWaitReason?)DhlWaitReason.UntiedByHand,
            (await ParcelAsync(fixture, tenant, parcel)).WaitReason
        );
    }

    [RequiresDockerFact]
    public async Task ATiedParcel_TiedAgain_LeavesItsOldOrders()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(2, "Elif Doğan", "Bursa", 1500m, ShipDay.AddDays(-3)),
            WhatsApp(3, "Zeynep Arslan", "Afyonkarahisar", 300m, ShipDay.AddDays(-3))
        );
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000109", ShipDay)))[0];
        await SeedTieAsync(fixture, tenant, parcel, orders[0], orders[2]);

        // The person finds the first two wrong; the third stays, so it is tied again with the second.
        var again = await TieAsync(tenant, parcel, [orders[1], orders[2]]);

        Assert.True(again.IsSuccess, again.IsFailure ? again.Error.Code : null);
        var first = await OrderAsync(fixture, tenant, orders[0]);
        Assert.Equal((null, TrackedOrderStatus.Open, null), (first.DhlParcelId, first.Status, first.TrackingNumber));
        Assert.Equal((int?)parcel, (await OrderAsync(fixture, tenant, orders[1])).DhlParcelId);
        Assert.Equal((int?)parcel, (await OrderAsync(fixture, tenant, orders[2])).DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsParcel_IsNotFound()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(
                fixture,
                mine,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, theirs, Waiting("100000000110", ShipDay)))[0];

        var tied = await TieAsync(mine, parcel, [order]);
        var untied = await UntieAsync(mine, parcel);

        Assert.Equal(OrderTrackingErrors.DhlParcelNotFound, tied.Error);
        Assert.Equal(OrderTrackingErrors.DhlParcelNotFound, untied.Error);
        Assert.Equal((DhlWaitReason?)DhlWaitReason.NoOrder, (await ParcelAsync(fixture, theirs, parcel)).WaitReason);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsOrder_IsNotFound()
    {
        var mine = await ATenantAsync(fixture);
        var theirs = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(
                fixture,
                theirs,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, mine, Waiting("100000000111", ShipDay)))[0];

        var tied = await TieAsync(mine, parcel, [order]);

        Assert.Equal(OrderTrackingErrors.OrderNotFound, tied.Error);
        Assert.Null((await OrderAsync(fixture, theirs, order)).DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task Untying_PutsTheParcelBackInTheList_AndReopensTheOrder()
    {
        var tenant = await ATenantAsync(fixture);
        var orders = await SeedOrdersAsync(
            fixture,
            tenant,
            WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1000m, ShipDay.AddDays(-4)),
            WhatsApp(2, "Zeynep Arslan", "Afyonkarahisar", 500m, ShipDay.AddDays(-3))
        );
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000112", ShipDay, amount: 1500m)))[0];
        Assert.True((await TieAsync(tenant, parcel, orders)).IsSuccess);

        var untied = await UntieAsync(tenant, parcel);

        Assert.True(untied.IsSuccess, untied.IsFailure ? untied.Error.Code : null);
        foreach (var id in orders)
        {
            var order = await OrderAsync(fixture, tenant, id);
            Assert.Equal(
                (null, TrackedOrderStatus.Open, null, null),
                (order.DhlParcelId, order.Status, order.TrackingNumber, order.CarrierStep)
            );
        }
        await using var db = fixture.CreateContext(tenant);
        var listed = await new GetDhlParcelsQueryHandler(db).Handle(new GetDhlParcelsQuery(), CancellationToken.None);
        var waiting = Assert.Single(listed.Value.Items);
        Assert.Equal(
            (parcel, (DhlWaitReason?)DhlWaitReason.UntiedByHand, 0),
            (waiting.Id, waiting.WaitReason, waiting.OrderIds.Count)
        );
    }

    [RequiresDockerFact]
    public async Task UntyingAParcelThatWaits_ChangesNothing()
    {
        var tenant = await ATenantAsync(fixture);
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000113", ShipDay)))[0];

        Assert.True((await UntieAsync(tenant, parcel)).IsSuccess);

        Assert.Equal((DhlWaitReason?)DhlWaitReason.NoOrder, (await ParcelAsync(fixture, tenant, parcel)).WaitReason);
    }

    [RequiresDockerFact]
    public async Task BothCommands_AreRefused_WhileTheSwitchIsOff()
    {
        var tenant = await ATenantAsync(fixture, dhlOn: false);
        var order = (
            await SeedOrdersAsync(
                fixture,
                tenant,
                WhatsApp(1, "Zeynep Arslan", "Afyonkarahisar", 1500m, ShipDay.AddDays(-3))
            )
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000114", ShipDay)))[0];

        Assert.Equal(OrderTrackingErrors.DhlOff, (await TieAsync(tenant, parcel, [order])).Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, (await UntieAsync(tenant, parcel)).Error);
        Assert.Null((await OrderAsync(fixture, tenant, order)).DhlParcelId);
    }

    // ─── The command's shape ───────────────────────────────────────────────

    private static TestValidationResult<TieDhlParcelCommand> Validated(params int[] orderIds) =>
        new TieDhlParcelCommandValidator(new FakeLocalizer()).TestValidate(new TieDhlParcelCommand(1, orderIds, false));

    [Fact]
    public void OneToTenDistinctOrders_AreAccepted()
    {
        Validated(1).ShouldNotHaveAnyValidationErrors();
        Validated([.. Enumerable.Range(1, 10)]).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void NoOrders_MoreThanTen_Duplicates_AndNonPositiveIds_AreRefused()
    {
        Validated().ShouldHaveValidationErrorFor(x => x.OrderIds);
        Validated([.. Enumerable.Range(1, 11)]).ShouldHaveValidationErrorFor(x => x.OrderIds);
        Validated(4, 4).ShouldHaveValidationErrorFor(x => x.OrderIds);
        Validated(0).ShouldHaveValidationErrorFor("OrderIds[0]");
    }

    [Fact]
    public void TheParcelsId_MustBePositive()
    {
        new TieDhlParcelCommandValidator(new FakeLocalizer())
            .TestValidate(new TieDhlParcelCommand(0, [1], false))
            .ShouldHaveValidationErrorFor(x => x.ParcelId);
        new UntieDhlParcelCommandValidator(new FakeLocalizer())
            .TestValidate(new UntieDhlParcelCommand(0))
            .ShouldHaveValidationErrorFor(x => x.ParcelId);
    }
}

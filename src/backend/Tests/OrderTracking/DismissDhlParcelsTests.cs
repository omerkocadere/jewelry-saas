using ClosedXML.Excel;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.DismissDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.ExportDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlCounts;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.RestoreDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.TieDhlParcel;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Services.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using static KuyumSmart.Tests.OrderTracking.DhlParcelTestData;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Yok say": a person sets waiting parcels aside — one by one, or everything the Bekleyen list shows — and takes them back,
/// against a real database. A parcel set aside is in its own list and no other, counted apart, never tied by a rule, and
/// stays DHL's: the table keeps it, so the next upload does not bring it back as waiting. Every name, number and city here
/// is invented.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DismissDhlParcelsTests(SqlServerFixture fixture)
{
    private async Task<Result<int>> DismissAsync(
        FakeCurrentUser tenant,
        DismissDhlParcelsCommand command,
        IDhlWriteLock? takenBy = null
    )
    {
        await using var db = fixture.CreateContext(tenant);
        return await new DismissDhlParcelsCommandHandler(db, takenBy ?? new SqlDhlWriteLock(db)).Handle(
            command,
            CancellationToken.None
        );
    }

    private async Task<Result<int>> RestoreAsync(
        FakeCurrentUser tenant,
        RestoreDhlParcelsCommand command,
        IDhlWriteLock? takenBy = null
    )
    {
        await using var db = fixture.CreateContext(tenant);
        return await new RestoreDhlParcelsCommandHandler(db, takenBy ?? new SqlDhlWriteLock(db)).Handle(
            command,
            CancellationToken.None
        );
    }

    private async Task<IReadOnlyList<DhlParcelListItemDto>> ListedAsync(FakeCurrentUser tenant, GetDhlParcelsQuery query)
    {
        await using var db = fixture.CreateContext(tenant);
        var result = await new GetDhlParcelsQueryHandler(db).Handle(query, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return [.. result.Value.Items];
    }

    private async Task<DhlCountsDto> CountsAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        var result = await new GetDhlCountsQueryHandler(db).Handle(new GetDhlCountsQuery(), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<int[]> IdsAsync(FakeCurrentUser tenant, GetDhlParcelsQuery query) =>
        [.. (await ListedAsync(tenant, query)).Select(p => p.Id).Order()];

    /// <summary>Four waiting parcels — two delivered, two on the road — and a delivered one that is tied.</summary>
    private async Task<(FakeCurrentUser Tenant, int[] Waiting, int Tied, int Order)> SeedAsync()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var ids = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting("100000000301", ShipDay, "ALİ VELİ", "VAN", sentence: "Teslim Edildi", shortWord: "Teslim"),
            Waiting("100000000302", ShipDay, "AYŞE FATMA", "VAN", sentence: "Teslim Edildi", shortWord: "Teslim"),
            Waiting("100000000303", ShipDay, "MERAL SU", "RİZE"),
            Waiting("100000000304", ShipDay, "ZERRİN ÖZ", "SİVAS"),
            Waiting("100000000305", ShipDay, "ELİF DOĞAN", "BURSA", 900m, "Teslim Edildi", "Teslim")
        );
        await SeedTieAsync(fixture, tenant, ids[4], order);
        return (tenant, ids[..4], ids[4], order);
    }

    [RequiresDockerFact]
    public async Task DismissingByIds_SetsThemAside_AndTheListsAndTheCountsFollow()
    {
        var (tenant, waiting, tied, _) = await SeedAsync();

        var dismissed = await DismissAsync(tenant, new DismissDhlParcelsCommand { ParcelIds = [waiting[0], waiting[2]] });

        Assert.Equal(2, dismissed.Value);
        // Waiting no longer; not tied either; in a list of its own.
        Assert.Equal([waiting[1], waiting[3]], await IdsAsync(tenant, new GetDhlParcelsQuery()));
        Assert.Equal([tied], await IdsAsync(tenant, new GetDhlParcelsQuery { Waiting = false }));
        var aside = await ListedAsync(tenant, new GetDhlParcelsQuery { Dismissed = true });
        Assert.Equal([waiting[0], waiting[2]], aside.Select(p => p.Id).Order());
        Assert.All(aside, p => Assert.Equal((DhlWaitReason?)DhlWaitReason.Dismissed, p.WaitReason));
        Assert.All(aside, p => Assert.Null(p.Best));
        var counts = await CountsAsync(tenant);
        Assert.Equal((2, 1, 2), (counts.Waiting, counts.Tied, counts.Dismissed));
    }

    /// <summary>
    /// The bulk is "what this list shows": the same question the Bekleyen list asks (here, delivered parcels), so "every
    /// delivered parcel nobody has an order for" is one press.
    /// </summary>
    [RequiresDockerFact]
    public async Task DismissingWhatTheListShows_TakesEveryWaitingParcelItsQuestionMatches()
    {
        var (tenant, waiting, tied, order) = await SeedAsync();

        var dismissed = await DismissAsync(
            tenant,
            new DismissDhlParcelsCommand { Steps = [CarrierStep.OutForDelivery], ExpectedCount = 2 }
        );

        Assert.Equal(2, dismissed.Value);
        Assert.Equal([waiting[2], waiting[3]], await IdsAsync(tenant, new GetDhlParcelsQuery { Dismissed = true }));
        Assert.Equal([waiting[0], waiting[1]], await IdsAsync(tenant, new GetDhlParcelsQuery()));
        // A tied parcel is none of the waiting list's, whatever the question matches: it keeps its order.
        Assert.Equal(tied, (await OrderAsync(fixture, tenant, order)).DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task TheIds_NarrowTheQuestion_NeverWidenIt()
    {
        var (tenant, waiting, _, _) = await SeedAsync();

        // Two parcels asked for, one of them not delivered: only the delivered one is in the question.
        var dismissed = await DismissAsync(
            tenant,
            new DismissDhlParcelsCommand { ParcelIds = [waiting[0], waiting[2]], Steps = [CarrierStep.Delivered] }
        );

        Assert.Equal(1, dismissed.Value);
        Assert.Equal([waiting[0]], await IdsAsync(tenant, new GetDhlParcelsQuery { Dismissed = true }));
    }

    /// <summary>A tied parcel holds orders; asked for by its id it is still left alone — it is untied first.</summary>
    [RequiresDockerFact]
    public async Task ATiedParcel_IsNeverDismissed_NotEvenByItsId()
    {
        var (tenant, _, tied, order) = await SeedAsync();

        var dismissed = await DismissAsync(tenant, new DismissDhlParcelsCommand { ParcelIds = [tied] });

        Assert.Equal(0, dismissed.Value);
        Assert.Null((await ParcelAsync(fixture, tenant, tied)).WaitReason);
        Assert.Equal(tied, (await OrderAsync(fixture, tenant, order)).DhlParcelId);
    }

    /// <summary>
    /// What a person confirmed is what happens: the count the screen showed is sent, and a list that changed meanwhile —
    /// an upload landed — is refused whole, nothing set aside.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnExpectedCountThatIsNotTheCount_RefusesTheWholeThing()
    {
        var (tenant, _, _, _) = await SeedAsync();

        var refused = await DismissAsync(tenant, new DismissDhlParcelsCommand { ExpectedCount = 3 });

        Assert.Equal(OrderTrackingErrors.DhlSelectionChanged, refused.Error);
        Assert.Empty(await ListedAsync(tenant, new GetDhlParcelsQuery { Dismissed = true }));
        Assert.Equal(4, (await CountsAsync(tenant)).Waiting);
    }

    [RequiresDockerFact]
    public async Task ARestore_PutsTheParcelsBackToWait_AndLeavesTheWaitingOnesAlone()
    {
        var (tenant, waiting, _, _) = await SeedAsync();
        await DismissAsync(tenant, new DismissDhlParcelsCommand { ParcelIds = [waiting[0], waiting[1]] });

        var restored = await RestoreAsync(
            tenant,
            new RestoreDhlParcelsCommand { ParcelIds = [waiting[0], waiting[2]], ExpectedCount = 1 }
        );

        // waiting[2] was never set aside, so it is not the restore's.
        Assert.Equal(1, restored.Value);
        var back = await ParcelAsync(fixture, tenant, waiting[0]);
        Assert.Equal(((DhlWaitReason?)DhlWaitReason.NoOrder, (int?)null), (back.WaitReason, back.WaitOrderId));
        Assert.Equal([waiting[1]], await IdsAsync(tenant, new GetDhlParcelsQuery { Dismissed = true }));
        var counts = await CountsAsync(tenant);
        Assert.Equal((3, 1), (counts.Waiting, counts.Dismissed));
    }

    [RequiresDockerFact]
    public async Task RestoringWhatTheListShows_TakesBackEveryDismissedParcel()
    {
        var (tenant, waiting, _, _) = await SeedAsync();
        await DismissAsync(tenant, new DismissDhlParcelsCommand());

        var restored = await RestoreAsync(tenant, new RestoreDhlParcelsCommand { Steps = [CarrierStep.Delivered] });

        Assert.Equal(2, restored.Value);
        Assert.Equal([waiting[0], waiting[1]], await IdsAsync(tenant, new GetDhlParcelsQuery()));
        Assert.Equal([waiting[2], waiting[3]], await IdsAsync(tenant, new GetDhlParcelsQuery { Dismissed = true }));
    }

    /// <summary>A person's tie takes a parcel out of the set-aside as it takes a waiting one out of the waiting.</summary>
    [RequiresDockerFact]
    public async Task ADismissedParcel_CanBeTiedByHand_LikeAnyWaitingOne()
    {
        var tenant = await ATenantAsync(fixture);
        var order = (
            await SeedOrdersAsync(fixture, tenant, WhatsApp(1, "Elif Doğan", "Bursa", 900m, ShipDay.AddDays(-3)))
        )[0];
        var parcel = (await SeedParcelsAsync(fixture, tenant, Waiting("100000000306", ShipDay, "ELİF DOĞAN", "BURSA", 900m)))[0];
        await DismissAsync(tenant, new DismissDhlParcelsCommand { ParcelIds = [parcel] });

        await using (var db = fixture.CreateContext(tenant))
        {
            var tied = await new TieDhlParcelCommandHandler(db, new FixedTimeProvider(Now), new SqlDhlWriteLock(db)).Handle(
                new TieDhlParcelCommand(parcel, [order], false),
                CancellationToken.None
            );
            Assert.True(tied.IsSuccess, tied.IsFailure ? tied.Error.Code : null);
        }

        Assert.Null((await ParcelAsync(fixture, tenant, parcel)).WaitReason);
        Assert.Equal(parcel, (await OrderAsync(fixture, tenant, order)).DhlParcelId);
        Assert.Equal(0, (await CountsAsync(tenant)).Dismissed);
    }

    /// <summary>The Excel of a tab is the tab's: the set-aside list says why each parcel is not waiting.</summary>
    [RequiresDockerFact]
    public async Task TheExcel_OfTheSetAsideTab_HoldsOnlyThoseParcels()
    {
        var (tenant, waiting, _, _) = await SeedAsync();
        await DismissAsync(tenant, new DismissDhlParcelsCommand { ParcelIds = [waiting[0]] });

        await using var db = fixture.CreateContext(tenant);
        var result = await new ExportDhlParcelsQueryHandler(
            db,
            new FakeLocalizer(),
            new ExcelBuilder(),
            new ExcelBuilder()
        ).Handle(new ExportDhlParcelsQuery { Dismissed = true }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var sheet = new XLWorkbook(new MemoryStream(result.Value)).Worksheet(1);
        Assert.Equal(2, sheet.LastRowUsed()?.RowNumber());
        var header = sheet.Row(1).CellsUsed().Single(c => c.GetString() == "Export.Dhl.WaitReason").Address.ColumnNumber;
        Assert.Equal("Export.Dhl.WaitReason.Dismissed", sheet.Cell(2, header).GetString());
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsParcels_AreNeitherDismissedNorRestoredNorCounted()
    {
        var (mine, waiting, _, _) = await SeedAsync();
        var (theirs, theirWaiting, _, _) = await SeedAsync();

        // Their ids, asked by my session: the tenant filter has no such parcel.
        var dismissed = await DismissAsync(mine, new DismissDhlParcelsCommand { ParcelIds = theirWaiting });

        Assert.Equal(0, dismissed.Value);
        Assert.Equal(4, (await CountsAsync(theirs)).Waiting);
        await DismissAsync(mine, new DismissDhlParcelsCommand());
        Assert.Equal((0, 4), ((await CountsAsync(mine)).Waiting, (await CountsAsync(mine)).Dismissed));
        Assert.Equal((4, 0), ((await CountsAsync(theirs)).Waiting, (await CountsAsync(theirs)).Dismissed));
        Assert.Equal(4, waiting.Length);
    }

    [RequiresDockerFact]
    public async Task BothCommands_AreRefused_WhileTheSwitchIsOff()
    {
        var tenant = await ATenantAsync(fixture, dhlOn: false);

        var dismissed = await DismissAsync(tenant, new DismissDhlParcelsCommand());
        var restored = await RestoreAsync(tenant, new RestoreDhlParcelsCommand());

        Assert.Equal(OrderTrackingErrors.DhlOff, dismissed.Error);
        Assert.Equal(OrderTrackingErrors.DhlOff, restored.Error);
    }

    /// <summary>They write a parcel's wait, so they wait their turn with the upload, the tie and the untie.</summary>
    [RequiresDockerFact]
    public async Task BothCommands_AnswerDhlBusy_WhenTheLockIsNotGiven_AndWriteNothing()
    {
        var (tenant, waiting, _, _) = await SeedAsync();

        var dismissed = await DismissAsync(tenant, new DismissDhlParcelsCommand(), new RefusingLock());
        Assert.Equal(OrderTrackingErrors.DhlBusy, dismissed.Error);
        Assert.Equal(4, (await CountsAsync(tenant)).Waiting);

        await DismissAsync(tenant, new DismissDhlParcelsCommand { ParcelIds = [waiting[0]] });
        var restored = await RestoreAsync(tenant, new RestoreDhlParcelsCommand(), new RefusingLock());
        Assert.Equal(OrderTrackingErrors.DhlBusy, restored.Error);
        Assert.Equal(1, (await CountsAsync(tenant)).Dismissed);
    }

    private sealed class RefusingLock : IDhlWriteLock
    {
        public Task<bool> TryTakeAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    }

    /// <summary>
    /// The ids are a short list a person picked or a page's rows, never "nothing": an empty list would otherwise read as no
    /// narrowing and set aside everything that waits.
    /// </summary>
    [Fact]
    public void TheIds_AreNeverAnEmptyList_NorLongerThanAPage_AndTheExpectedCountNeverNegative()
    {
        var validator = new DismissDhlParcelsCommandValidator(new FakeLocalizer());
        var restore = new RestoreDhlParcelsCommandValidator(new FakeLocalizer());

        validator.TestValidate(new DismissDhlParcelsCommand { ParcelIds = [] }).ShouldHaveValidationErrorFor(x => x.ParcelIds);
        validator
            .TestValidate(new DismissDhlParcelsCommand { ParcelIds = [.. Enumerable.Range(1, 501)] })
            .ShouldHaveValidationErrorFor(x => x.ParcelIds);
        validator
            .TestValidate(new DismissDhlParcelsCommand { ExpectedCount = -1 })
            .ShouldHaveValidationErrorFor(x => x.ExpectedCount);
        restore.TestValidate(new RestoreDhlParcelsCommand { ParcelIds = [] }).ShouldHaveValidationErrorFor(x => x.ParcelIds);
        validator.TestValidate(new DismissDhlParcelsCommand()).ShouldNotHaveAnyValidationErrors();
        validator
            .TestValidate(new DismissDhlParcelsCommand { ParcelIds = [1, 2], ExpectedCount = 2, SearchTerm = "hande" })
            .ShouldNotHaveAnyValidationErrors();
    }
}

using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Who may decide a kasa transfer and who may take it back — the one rule the two commands refuse by and
/// every read of a transfer answers with.
/// </summary>
/// <remarks>
/// The rule on its own, fact by fact. That the reads and the commands really ask it, with the drawers a
/// seller works read from the database, is <see cref="VaultTransferAcrossStoresTests"/>.
/// </remarks>
public class VaultTransferAccessTests
{
    private const int Sender = 7;

    private static readonly FakeCurrentUser TheSender = new() { Role = AppRoles.StoreStaff, UserId = Sender };
    private static readonly FakeCurrentUser AnotherSeller = new() { Role = AppRoles.StoreStaff, UserId = 8 };
    private static readonly FakeCurrentUser AStockOfficer = new() { Role = AppRoles.StockOfficer, UserId = 9 };
    private static readonly FakeCurrentUser TheOwner = new() { UserId = 1 };
    private static readonly FakeCurrentUser TheOwnerWhoSentIt = new() { UserId = Sender };
    private static readonly FakeCurrentUser APlatformAdmin = FakeCurrentUser.SuperAdmin();

    private static Error? Review(
        FakeCurrentUser user,
        bool worksTarget,
        VaultTransferStatus status = VaultTransferStatus.Pending
    ) => VaultTransferAccess.ReviewRefusal(status, Sender, worksTarget, user);

    private static Error? Cancel(FakeCurrentUser user, VaultTransferStatus status = VaultTransferStatus.Pending) =>
        VaultTransferAccess.CancelRefusal(status, Sender, user);

    [Fact]
    public void WhoeverWorksTheReceivingDrawer_MayDecideIt_UnlessTheySentItThemselves()
    {
        Assert.Null(Review(AnotherSeller, worksTarget: true));
        Assert.Null(Review(AStockOfficer, worksTarget: true));

        // That is the entire point of asking the receiving side.
        Assert.Equal(VaultTransferErrors.SelfReview, Review(TheSender, worksTarget: true));
    }

    [Fact]
    public void WhoeverDoesNotWorkTheReceivingDrawer_MayNotDecideIt_AndIsToldThatFirst()
    {
        Assert.Equal(VaultErrors.NotAssigned, Review(AnotherSeller, worksTarget: false));

        // "Not yours to receive" before "you sent it yourself": the second is true only of someone the first lets through.
        Assert.Equal(VaultErrors.NotAssigned, Review(TheSender, worksTarget: false));
    }

    [Fact]
    public void AnAdmin_MayAcceptTheirOwn()
    {
        // They are who the rule protects, and a tenant with one person in it has to be able to accept its own.
        Assert.Null(Review(TheOwnerWhoSentIt, worksTarget: true));
        Assert.Null(Review(TheOwner, worksTarget: true));
        Assert.Null(Review(APlatformAdmin, worksTarget: true));
    }

    [Fact]
    public void OnlyTheSenderOrAnAdmin_MayTakeItBack()
    {
        Assert.Null(Cancel(TheSender));
        Assert.Null(Cancel(TheOwner));
        Assert.Null(Cancel(APlatformAdmin));

        Assert.Equal(VaultTransferErrors.NotInitiator, Cancel(AnotherSeller));
        Assert.Equal(VaultTransferErrors.NotInitiator, Cancel(AStockOfficer));
    }

    [Theory]
    [InlineData(VaultTransferStatus.Approved)]
    [InlineData(VaultTransferStatus.Rejected)]
    [InlineData(VaultTransferStatus.Cancelled)]
    public void ADecidedTransfer_IsNobodysToDecideOrTakeBack(VaultTransferStatus decided)
    {
        // Whoever asks, and before anything about them is: the row is right there, it just is not pending any more.
        foreach (var user in new[] { TheSender, AnotherSeller, AStockOfficer, TheOwner, APlatformAdmin })
        {
            Assert.Equal(VaultTransferErrors.NotPending, Review(user, worksTarget: true, decided));
            Assert.Equal(VaultTransferErrors.NotPending, Review(user, worksTarget: false, decided));
            Assert.Equal(VaultTransferErrors.NotPending, Cancel(user, decided));
        }
    }

    [Fact]
    public void ATransferNobodyIsOnRecordAsHavingSent_IsNoSellersToTakeBack()
    {
        // A row written with no audit stamp names no sender — which is not the same as naming this one.
        Assert.Equal(
            VaultTransferErrors.NotInitiator,
            VaultTransferAccess.CancelRefusal(VaultTransferStatus.Pending, initiatedByUserId: null, AnotherSeller)
        );
        Assert.Null(
            VaultTransferAccess.ReviewRefusal(VaultTransferStatus.Pending, null, worksTarget: true, AnotherSeller)
        );
    }
}

using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the transfer state machine and the mode that decides whether value waits in transit.
/// </summary>
public class VaultTransferTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 23, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Transfer 9's transaction on drawer 1, the end it left from.</summary>
    private static readonly VaultTransaction Transfer9 = VaultTransaction.Open(1, VaultSourceKind.VaultTransfer, 9, Noon);

    private static VaultTransferItem TwoCoins() =>
        VaultTransferItem.Create(ValuableRef.From(ValuableKind.GoldCoin, null, null, 3), 2m);

    private static VaultTransfer Transfer(bool needsApproval) =>
        VaultTransfer.Start(1, 2, Noon, "vitrine", [TwoCoins()], needsApproval);

    [Fact]
    public void UnderAModeThatNeedsNoApproval_ItStartsAlreadyApproved()
    {
        // And nobody reviewed it. A null reviewer on an approved transfer is the shop's own mode, not
        // a missing record — the screen must not read it as "waiting".
        var transfer = Transfer(needsApproval: false);

        Assert.Equal(VaultTransferStatus.Approved, transfer.Status);
        Assert.Null(transfer.ReviewedByUserId);
    }

    [Fact]
    public void UnderApproval_ItWaits()
    {
        Assert.Equal(VaultTransferStatus.Pending, Transfer(needsApproval: true).Status);
    }

    [Fact]
    public void ATransferIsReviewedOnce()
    {
        var transfer = Transfer(needsApproval: true);

        Assert.True(transfer.Approve(reviewerUserId: 4, Noon, note: null));

        // The race this exists for: one person accepts while another takes it back. Both writing their
        // movements would land the value in the target drawer *and* return it to the source.
        Assert.False(transfer.Reject(reviewerUserId: 5, Noon, note: null));
        Assert.False(transfer.Cancel(actorUserId: 5, Noon, note: null));
        Assert.Equal(VaultTransferStatus.Approved, transfer.Status);
    }

    [Fact]
    public void ARefusalAndACancellationBothSendTheValueBack()
    {
        var rejected = Transfer(needsApproval: true);
        rejected.Reject(reviewerUserId: 4, Noon, note: null);

        var cancelled = Transfer(needsApproval: true);
        cancelled.Cancel(actorUserId: 4, Noon, note: null);

        Assert.True(rejected.WasReturnedToSource);
        Assert.True(cancelled.WasReturnedToSource);
        Assert.False(Transfer(needsApproval: false).WasReturnedToSource);
    }

    [Fact]
    public void ATransferToTheSameDrawer_IsRefused()
    {
        // Not a no-op: two movements that cancel out leave a row in both histories reading as value
        // having moved when none did.
        Assert.Throws<ArgumentException>(() => VaultTransfer.Start(1, 1, Noon, null, [TwoCoins()], false));
    }

    [Fact]
    public void ATransferWithNoLines_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => VaultTransfer.Start(1, 2, Noon, null, [], false));
    }

    [Fact]
    public void OnlyRequireApproval_LeavesValueInTransit()
    {
        Assert.True(VaultTransferApprovalMode.RequireApproval.NeedsApproval());
        Assert.False(VaultTransferApprovalMode.Open.NeedsApproval());
        Assert.False(VaultTransferApprovalMode.RequirePermission.NeedsApproval());
    }

    [Fact]
    public void OnlyOpen_LetsAPlainSellerStartOne()
    {
        Assert.True(VaultTransferApprovalMode.Open.AnySellerMayInitiate());
        Assert.False(VaultTransferApprovalMode.RequirePermission.AnySellerMayInitiate());
        Assert.False(VaultTransferApprovalMode.RequireApproval.AnySellerMayInitiate());
    }

    [Fact]
    public void AReversalReturningValue_AddsToTheDrawer()
    {
        // The sign that a refused transfer depends on. Reversal has no natural direction, so the caller
        // says — and saying "Out" here would empty the source drawer a second time.
        var movement = VaultMovement.Create(
            Transfer9,
            ValuableRef.From(ValuableKind.GoldCoin, null, null, 3),
            quantity: 2m,
            VaultMovementType.Reversal,
            new VaultMovementContext(Noon, 4, "Test"),
            VaultDirection.In
        );

        Assert.Equal(2m, movement.Quantity);
    }

    [Fact]
    public void AReversalWithNoDirection_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            VaultMovement.Create(
                Transfer9,
                ValuableRef.From(ValuableKind.ScrapGold, null, Karat.Karat22, null),
                quantity: 2m,
                VaultMovementType.Reversal,
                new VaultMovementContext(Noon, 4, "Test")
            )
        );
    }
}

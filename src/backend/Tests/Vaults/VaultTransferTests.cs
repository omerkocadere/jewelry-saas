using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the transfer state machine: every transfer waits to be accepted, and is decided once.
/// </summary>
public class VaultTransferTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 23, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Transfer 9's transaction on drawer 1, the end it left from.</summary>
    private static readonly VaultTransaction Transfer9 = VaultTransaction.Open(1, VaultSourceKind.VaultTransfer, 9, Noon);

    private static VaultTransferItem TwoCoins() =>
        VaultTransferItem.Create(ValuableRef.From(ValuableKind.GoldCoin, null, null, 3), 2m);

    private static VaultTransfer Transfer() => VaultTransfer.Start(1, 2, Noon, "vitrine", [TwoCoins()]);

    [Fact]
    public void ATransfer_AlwaysStartsWaiting_WithNobodyHavingReviewedIt()
    {
        // There is no way to start one already approved: the value is in transit until the receiving
        // side says it arrived, whichever two drawers it is between.
        var transfer = Transfer();

        Assert.Equal(VaultTransferStatus.Pending, transfer.Status);
        Assert.Null(transfer.ReviewedByUserId);
        Assert.Null(transfer.ReviewedAt);
    }

    [Fact]
    public void ATransferIsReviewedOnce()
    {
        var transfer = Transfer();

        Assert.True(transfer.Approve(reviewerUserId: 4, Noon, note: null));

        // The race this exists for: one person accepts while another takes it back. Both writing their
        // movements would land the value in the target drawer *and* return it to the source.
        Assert.False(transfer.Reject(reviewerUserId: 5, Noon, note: null));
        Assert.False(transfer.Cancel(actorUserId: 5, Noon, note: null));
        Assert.Equal(VaultTransferStatus.Approved, transfer.Status);
    }

    [Fact]
    public void AcceptingRecordsWhoAndWhen()
    {
        var transfer = Transfer();
        transfer.Approve(reviewerUserId: 4, Noon.AddHours(1), note: "geldi");

        Assert.Equal(4, transfer.ReviewedByUserId);
        Assert.Equal(Noon.AddHours(1), transfer.ReviewedAt);
        Assert.Equal("geldi", transfer.ReviewNote);
    }

    [Fact]
    public void ARefusalAndACancellationBothSendTheValueBack_AnAcceptanceDoesNot()
    {
        var rejected = Transfer();
        rejected.Reject(reviewerUserId: 4, Noon, note: null);

        var cancelled = Transfer();
        cancelled.Cancel(actorUserId: 4, Noon, note: null);

        var approved = Transfer();
        approved.Approve(reviewerUserId: 4, Noon, note: null);

        Assert.True(rejected.WasReturnedToSource);
        Assert.True(cancelled.WasReturnedToSource);
        Assert.False(approved.WasReturnedToSource);
        Assert.False(Transfer().WasReturnedToSource);
    }

    [Fact]
    public void ATransferToTheSameDrawer_IsRefused()
    {
        // Not a no-op: two movements that cancel out leave a row in both histories reading as value
        // having moved when none did.
        Assert.Throws<ArgumentException>(() => VaultTransfer.Start(1, 1, Noon, null, [TwoCoins()]));
    }

    [Fact]
    public void ATransferWithNoLines_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => VaultTransfer.Start(1, 2, Noon, null, []));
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
                ValuableRef.From(ValuableKind.Gold, null, Karat.Karat22, null),
                quantity: 2m,
                VaultMovementType.Reversal,
                new VaultMovementContext(Noon, 4, "Test")
            )
        );
    }
}

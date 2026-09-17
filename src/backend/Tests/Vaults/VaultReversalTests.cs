using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins how a cancelled document takes its movements back out of a drawer.
/// </summary>
/// <remarks>
/// A cancellation is not a delete — the original movement stays and an opposite one joins it, so the
/// drawer can still be reconstructed for any moment. That opposite has to go whichever way the
/// original did not, which is why it is the one document-borne type with no natural sign.
/// </remarks>
public class VaultReversalTests
{
    private static readonly VaultMovementContext Context = new(
        new DateTimeOffset(2026, 8, 24, 9, 0, 0, TimeSpan.FromHours(3)),
        ActorId: 7,
        ActorFullName: "Ömer Koçadere",
        SourceKind: VaultSourceKind.SaleDocument,
        SourceId: 12
    );

    [Fact]
    public void AReversal_HasNoDirectionOfItsOwn()
    {
        // Neither way is the safe guess: one puts back metal the customer already took, the other
        // takes out metal that is physically there. So the caller is made to say.
        Assert.Null(VaultMovementType.Reversal.NaturalSign());
    }

    [Fact]
    public void AReversalWithNoDirection_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() =>
            VaultMovement.Create(1, ValuableRef.ScrapGold(Karat.Karat22), 34.55m, VaultMovementType.Reversal, Context)
        );
    }

    [Theory]
    [InlineData(VaultDirection.Out, -34.55)]
    [InlineData(VaultDirection.In, 34.55)]
    public void AReversal_GoesTheWayItIsTold(VaultDirection direction, decimal expected)
    {
        var movement = VaultMovement.Create(
            1,
            ValuableRef.ScrapGold(Karat.Karat22),
            34.55m,
            VaultMovementType.Reversal,
            Context,
            direction
        );

        Assert.Equal(expected, movement.Quantity);
    }

    [Fact]
    public void AReversal_IsNotSomethingAPersonTypesIn()
    {
        // It only ever arrives as the consequence of cancelling a document. Offering it on the manual
        // movement screen would be a way to move a drawer with no document behind it.
        Assert.False(VaultMovementType.Reversal.IsRecordableByHand());
    }

    [Theory]
    [InlineData(VaultMovementType.SaleTender, 34.55)]
    [InlineData(VaultMovementType.SaleItemOut, -34.55)]
    public void ReversingAMovement_IsTheOppositeQuantity(VaultMovementType type, decimal original)
    {
        // A movement carries nothing but a quantity, so the opposite quantity is the whole undo: same
        // drawer, same valuable, the other way — whichever way the original went.
        var movement = VaultMovement.Create(7, ValuableRef.ScrapGold(Karat.Karat22), 34.55m, type, Context);

        var reversal = movement.Reverse(Context with { Description = "İptal" });

        Assert.Equal(original, movement.Quantity);
        Assert.Equal(-original, reversal.Quantity);
        Assert.Equal(VaultMovementType.Reversal, reversal.MovementType);
        Assert.Equal(movement.VaultId, reversal.VaultId);
        Assert.Equal(movement.Asset, reversal.Asset);
        Assert.Equal("İptal", reversal.Description);
    }

    [Fact]
    public void ReversingAMovement_UndoesItExactly()
    {
        var balance = VaultBalance.Open(1, ValuableRef.ScrapGold(Karat.Karat22));

        var original = VaultMovement.Create(
            1,
            ValuableRef.ScrapGold(Karat.Karat22),
            34.55m,
            VaultMovementType.SaleTender,
            Context
        );

        Assert.True(balance.TryApply(original));
        Assert.Equal(34.55m, balance.Quantity);

        Assert.True(balance.TryApply(original.Reverse(Context)));
        Assert.Equal(0m, balance.Quantity);
    }
}

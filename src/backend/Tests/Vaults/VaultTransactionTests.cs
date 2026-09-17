using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A drawer transaction names its source exactly when it is not hand-typed, and its lines are on its
/// drawer.
/// </summary>
/// <remarks>
/// A drawer's history is read by header, one per drawer and source. A hand-typed header with a source,
/// or a transfer's without one, would slip past the unique index that keeps a source to one header per
/// drawer — so the factory refuses both, and <c>VaultTransactionConstraintTests</c> pins that the table
/// does too.
/// </remarks>
public class VaultTransactionTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 17, 12, 0, 0, TimeSpan.Zero);

    private static readonly VaultMovementContext Context = new(Noon, ActorId: 1, ActorFullName: "Ayşe");

    [Fact]
    public void ATransaction_NamesASource_ExactlyWhenItIsNotHandTyped()
    {
        foreach (var kind in Enum.GetValues<VaultSourceKind>())
        {
            VaultTransaction Opened(int? sourceId) => VaultTransaction.Open(7, kind, sourceId, Noon);

            if (kind == VaultSourceKind.Manual)
            {
                Assert.Null(Opened(null).SourceId);
                Assert.Throws<ArgumentException>(() => Opened(12));
            }
            else
            {
                Assert.Equal(12, Opened(12).SourceId);
                Assert.Throws<ArgumentException>(() => Opened(null));
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void ASourceThatWasNeverSaved_IsRefused(int sourceId)
    {
        // A fiş or transfer posted before it was saved has id 0, and a header naming it is one no
        // cancellation can ever find again.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            VaultTransaction.Open(7, VaultSourceKind.SaleDocument, sourceId, Noon)
        );
    }

    [Fact]
    public void ATransaction_KeepsItsDrawerSourceAndTime()
    {
        var transfer = VaultTransaction.Open(7, VaultSourceKind.VaultTransfer, 12, Noon);

        Assert.Equal(
            (7, VaultSourceKind.VaultTransfer, (int?)12, Noon),
            (transfer.VaultId, transfer.SourceKind, transfer.SourceId, transfer.OccurredAt)
        );
        Assert.Empty(transfer.Movements);
    }

    [Fact]
    public void AMovement_IsOnItsTransactionsDrawer()
    {
        // The line carries the drawer too — the balance and the asset filter read it — and it is
        // copied from the header, never given separately.
        var transaction = VaultTransaction.Open(7, VaultSourceKind.Manual, sourceId: null, Noon);

        var movement = VaultMovement.Create(
            transaction,
            ValuableRef.Cash(SettlementUnit.TRY),
            100m,
            VaultMovementType.Deposit,
            Context
        );

        Assert.Equal(7, movement.VaultId);
        Assert.Same(transaction, movement.Transaction);
    }

    [Fact]
    public void AMovement_NeedsATransaction()
    {
        Assert.Throws<ArgumentNullException>(() =>
            VaultMovement.Create(
                null!,
                ValuableRef.ScrapGold(Karat.Karat22),
                1m,
                VaultMovementType.Deposit,
                Context
            )
        );
    }
}

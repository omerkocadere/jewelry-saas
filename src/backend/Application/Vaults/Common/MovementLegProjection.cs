using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// A transaction that is not a fiş — a transfer, a cari entry, a hand-typed row — laid out as legs.
/// </summary>
/// <remarks>
/// <para><b>The drawer's own movements are the whole story here.</b> A fiş has a document that says
/// what crossed the counter, wherever it landed; these have nothing but the ledger lines they wrote,
/// so each line is a leg and nothing else is.</para>
///
/// <para><b>A quantity and a direction, nothing more.</b> A movement carries no price and no has
/// value — only a fiş earns — so those fields stay empty rather than being made up, and a seller loses
/// nothing to the earnings gate here.</para>
/// </remarks>
internal static class MovementLegProjection
{
    /// <summary>The movements as legs, oldest first — the order they happened in.</summary>
    /// <param name="vaultNames">
    /// Names by vault id. A name missing from it leaves the leg's name empty rather than dropping it.
    /// </param>
    public static IReadOnlyList<LegDto> Of(
        IEnumerable<VaultMovement> movements,
        IReadOnlyDictionary<int, string> vaultNames
    ) => [.. movements.OrderBy(m => m.OccurredAt).ThenBy(m => m.Id).Select(m => Leg(m, vaultNames))];

    private static LegDto Leg(VaultMovement movement, IReadOnlyDictionary<int, string> vaultNames) =>
        new(
            Id: $"movement:{movement.Id}",
            Kind: LegKind.VaultMovement,
            // Stored signed, drawn as a magnitude and a side like every other leg.
            Direction: movement.Quantity > 0m ? LegDirection.In : LegDirection.Out,
            Asset: ValuableRefDto.From(movement.Asset),
            ProductId: null,
            ProductCode: null,
            ProductName: null,
            TenderKind: null,
            MovementType: movement.MovementType,
            Quantity: Math.Abs(movement.Quantity),
            UnitPrice: null,
            Amount: null,
            AmountUnit: null,
            FineValue: null,
            CostAmount: null,
            CostCurrency: null,
            Profit: null,
            StandardAmount: null,
            RateUsed: null,
            Card: null,
            VaultId: movement.VaultId,
            VaultName: vaultNames.GetValueOrDefault(movement.VaultId),
            IsReversal: movement.MovementType == VaultMovementType.Reversal,
            ActorFullName: movement.ActorFullName,
            Description: movement.Description
        );
}

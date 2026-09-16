using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>What a leg is: which part of a transaction it was written from.</summary>
/// <remarks>Numbered from one so an unset value is never read as a product.</remarks>
public enum LegKind
{
    /// <summary>A barcoded piece off the shelf.</summary>
    Product = 1,

    /// <summary>An unbarcoded valuable handed over out of the drawer — coins, bullion, change.</summary>
    DrawerItem = 2,

    /// <summary>Something the customer handed over — cash, a card, a transfer, metal.</summary>
    Tender = 3,

    /// <summary>What the customer still owes after the fiş (cari alacak, "CA").</summary>
    Receivable = 4,

    /// <summary>What the shop still owes the customer after the fiş (cari borç, "CB").</summary>
    Payable = 5,

    /// <summary>A drawer movement that belongs to no fiş — a transfer, a count, a manual entry.</summary>
    VaultMovement = 6,
}

/// <summary>Which way a leg crossed the counter, from the shop's side.</summary>
public enum LegDirection
{
    /// <summary>Arrived: the shop is heavier by it.</summary>
    In = 1,

    /// <summary>Left: the shop is lighter by it.</summary>
    Out = 2,
}

/// <summary>A card tender's own terms, and the two figures they turn the goods price into.</summary>
/// <param name="Instalments">One for a single charge.</param>
/// <param name="CommissionRate">The bank's cut, as a percentage of what the terminal was given.</param>
/// <param name="Bearer">Whose money the cut was — the shop's, or added on top for the customer.</param>
/// <param name="Charged">What the terminal was given: the customer's card statement.</param>
/// <param name="Net">What the bank deposits: the shop's statement. The cut is <c>Charged − Net</c>.</param>
public sealed record LegCardDto(
    int Instalments,
    decimal? CommissionRate,
    CommissionBearer? Bearer,
    decimal Charged,
    decimal Net
);

/// <summary>
/// One leg of one transaction — the single shape the fiş screen and the Kasa Hareketleri list draw.
/// </summary>
/// <remarks>
/// <para><b>One shape for every kind of leg.</b> A ring, a banknote, a card slip, a debt left on the
/// account and a transfer between drawers are all "something crossed, this much, this way". Two
/// shapes — the old item and tender records — made every screen that shows a whole fiş reconcile
/// them by hand, and the residual had no row at all, so a document on veresiye never visibly
/// balanced.</para>
///
/// <para><b>What a seller may not read is marked, and <see cref="SaleConfidentiality"/> removes it.</b>
/// <see cref="FineValue"/>, <see cref="CostAmount"/>, <see cref="CostCurrency"/> and
/// <see cref="Profit"/> are withheld from every role that may not see earnings, because a fiş's profit
/// is nothing but the difference of its legs' has values. For a coin, hurda or money leg that is an
/// honest UI rather than a boundary — a seller can rebuild its has from what stays visible; only a piece
/// off the shelf, whose has includes the işçilik StoreStaff never sees, is genuinely protected. See
/// <see cref="SaleConfidentiality"/>.</para>
/// </remarks>
/// <param name="Id">
/// Unique within one transaction and stable across reads — <c>item:12</c>, <c>tender:7</c>,
/// <c>residual:418</c>. A string because the legs of one fiş come from three tables whose integer ids
/// collide.
/// </param>
/// <param name="Asset">The valuable that moved; <c>null</c> for a product and for a residual.</param>
/// <param name="MovementType">Set on a drawer-movement leg only.</param>
/// <param name="Quantity">
/// Grams, pieces, units of money — in the asset's own unit; always one for a product; the register's
/// own figure for a residual.
/// </param>
/// <param name="Amount">
/// What the leg came to in <paramref name="AmountUnit"/> — the line's money on a fiş, the debt in its
/// own register on a residual. <c>null</c> on a movement that carries only a quantity.
/// </param>
/// <param name="PureGoldGrams">
/// Fine gold that physically crossed, at nominal fineness — the figure printed on the fiş and weighed
/// into the drawer. <b>Visible to everyone.</b> For a piece off the shelf it is not what the piece
/// counts for, which adds işçilik; for a coin or hurda it is, as long as the shop keeps the catalog
/// çarpan and the hallmark milyem.
/// </param>
/// <param name="FineValue">
/// What the leg was worth in the fiş's own metal, as a magnitude — <paramref name="Direction"/> says
/// which side of the difference it sits on. <c>null</c> when nothing could value it, on a fixed-cost
/// fiş, and for any reader who may not see earnings.
/// </param>
/// <param name="CostAmount">A fixed-cost piece's cost, snapshotted at sale time. Withheld like the profit.</param>
/// <param name="CostCurrency">The currency <paramref name="CostAmount"/> and <paramref name="Profit"/> are in.</param>
/// <param name="Profit">What a fixed-cost line earned, in its cost currency. Withheld from sellers.</param>
/// <param name="StandardAmount">
/// The shop's own standard value for a tender, the figure the counter negotiated against. Visible:
/// the seller argues from it at the counter.
/// </param>
/// <param name="RateUsed">The market figure a line was quoted from, or the rate a residual was converted at.</param>
/// <param name="VaultId">
/// Where the leg landed or left from — the drawer, or the bank account a card settled in. <c>null</c>
/// for a piece off the shelf and for a residual, which live on no drawer ("Raf", "Cari").
/// </param>
/// <param name="IsReversal">A movement written by a cancellation.</param>
/// <param name="ActorFullName">Who did it — the seller on a fiş, the operator on a movement.</param>
public sealed record LegDto(
    string Id,
    LegKind Kind,
    LegDirection Direction,
    ValuableRefDto? Asset,
    int? ProductId,
    string? ProductCode,
    string? ProductName,
    TenderKind? TenderKind,
    VaultMovementType? MovementType,
    decimal Quantity,
    decimal? UnitPrice,
    decimal? Amount,
    SettlementUnit? AmountUnit,
    decimal PureGoldGrams,
    decimal? FineValue,
    decimal? CostAmount,
    DisplayCurrency? CostCurrency,
    decimal? Profit,
    decimal? StandardAmount,
    decimal? RateUsed,
    LegCardDto? Card,
    int? VaultId,
    string? VaultName,
    bool IsReversal,
    string? ActorFullName,
    string? Description
);

/// <summary>
/// A fiş, laid out as legs: what left (items), what arrived (tenders), and what is left between them.
/// </summary>
internal static class SaleLegProjection
{
    /// <summary>The document's legs, in the order the fiş reads.</summary>
    /// <param name="vaultNames">
    /// Names for the fiş's own drawer and every account a tender settled in. A name missing from it —
    /// an account since removed — leaves the leg's name empty rather than dropping the leg.
    /// </param>
    /// <remarks>
    /// Items first and tenders after them, each in the order they were written, then the residual —
    /// the order the counter entered them in, which is the order a jeweler reads a fiş back.
    /// </remarks>
    public static IReadOnlyList<LegDto> Of(SaleDocument document, IReadOnlyDictionary<int, string> vaultNames)
    {
        var legs = new List<LegDto>(document.Items.Count + document.Tenders.Count + 1);

        legs.AddRange(document.Items.OrderBy(i => i.Id).Select(item => ItemLeg(document, item, vaultNames)));
        legs.AddRange(document.Tenders.OrderBy(t => t.Id).Select(tender => TenderLeg(document, tender, vaultNames)));

        if (ResidualLeg(document) is { } residual)
            legs.Add(residual);

        return legs;
    }

    private static LegDto ItemLeg(
        SaleDocument document,
        SaleDocumentItem item,
        IReadOnlyDictionary<int, string> vaultNames
    )
    {
        // A piece comes off the shelf, and the shelf is no drawer.
        int? vaultId = item.ProductId is null ? document.VaultId : null;

        return new LegDto(
            Id: $"item:{item.Id}",
            Kind: item.ProductId is null ? LegKind.DrawerItem : LegKind.Product,
            Direction: LegDirection.Out,
            Asset: item.Asset is { } asset ? ValuableRefDto.From(asset) : null,
            ProductId: item.ProductId,
            ProductCode: item.ProductCode,
            ProductName: item.ProductName,
            TenderKind: null,
            MovementType: null,
            Quantity: item.Quantity,
            UnitPrice: item.UnitPrice,
            Amount: item.LineTotal,
            AmountUnit: document.Currency.ToSettlementUnit(),
            PureGoldGrams: item.PureGoldGrams,
            FineValue: item.FineValue,
            CostAmount: item.CostAmount,
            CostCurrency: item.CostCurrency,
            Profit: item.Profit,
            StandardAmount: null,
            RateUsed: null,
            Card: null,
            VaultId: vaultId,
            VaultName: NameOf(vaultId, vaultNames),
            IsReversal: false,
            ActorFullName: document.SellerFullName,
            Description: item.Description
        );
    }

    private static LegDto TenderLeg(
        SaleDocument document,
        SaleDocumentTender tender,
        IReadOnlyDictionary<int, string> vaultNames
    )
    {
        // A card and a havale land in the account they name; everything else in the fiş's drawer.
        var vaultId = tender.SettlementVaultId ?? document.VaultId;

        return new LegDto(
            Id: $"tender:{tender.Id}",
            Kind: LegKind.Tender,
            Direction: LegDirection.In,
            Asset: ValuableRefDto.From(tender.Asset),
            ProductId: null,
            ProductCode: null,
            ProductName: null,
            TenderKind: tender.TenderKind,
            MovementType: null,
            Quantity: tender.Quantity,
            UnitPrice: tender.UnitPrice,
            Amount: tender.LineAmount,
            AmountUnit: document.Currency.ToSettlementUnit(),
            PureGoldGrams: tender.PureGoldGrams,
            FineValue: tender.FineValue,
            CostAmount: null,
            CostCurrency: null,
            Profit: null,
            StandardAmount: tender.StandardAmount,
            RateUsed: tender.RateUsed,
            Card: tender.TenderKind.SettledByCard()
                ? new LegCardDto(
                    tender.Instalments ?? 1,
                    tender.CommissionRate,
                    tender.CommissionBearer,
                    tender.ChargedAmount,
                    tender.NetAmount
                )
                : null,
            VaultId: vaultId,
            VaultName: NameOf(vaultId, vaultNames),
            IsReversal: false,
            ActorFullName: document.SellerFullName,
            Description: tender.Description
        );
    }

    /// <summary>What the fiş left on the account, or <c>null</c> when it settled.</summary>
    /// <remarks>
    /// <b>A magnitude and a direction</b>, like every other leg, read off the money residual's sign —
    /// the one the ledger entry's type is read off too. A receivable is has arriving and a payable is
    /// has leaving, which is exactly how the fiş's profit counts them.
    /// </remarks>
    private static LegDto? ResidualLeg(SaleDocument document)
    {
        if (document.CurrentAccountAmount == 0m)
            return null;

        var owed = document.CurrentAccountAmount > 0m;

        return new LegDto(
            Id: $"residual:{document.Id}",
            Kind: owed ? LegKind.Receivable : LegKind.Payable,
            Direction: owed ? LegDirection.In : LegDirection.Out,
            Asset: null,
            ProductId: null,
            ProductCode: null,
            ProductName: null,
            TenderKind: null,
            MovementType: null,
            Quantity: Math.Abs(document.CurrentAccountUnitAmount),
            UnitPrice: null,
            Amount: Math.Abs(document.CurrentAccountUnitAmount),
            AmountUnit: document.CurrentAccountUnit,
            PureGoldGrams: 0m,
            FineValue: document.CurrentAccountFineValue is { } fine ? Math.Abs(fine) : null,
            CostAmount: null,
            CostCurrency: null,
            Profit: null,
            StandardAmount: null,
            RateUsed: document.CurrentAccountRate,
            Card: null,
            VaultId: null,
            VaultName: null,
            IsReversal: false,
            ActorFullName: document.SellerFullName,
            Description: null
        );
    }

    private static string? NameOf(int? vaultId, IReadOnlyDictionary<int, string> vaultNames) =>
        vaultId is { } id ? vaultNames.GetValueOrDefault(id) : null;
}

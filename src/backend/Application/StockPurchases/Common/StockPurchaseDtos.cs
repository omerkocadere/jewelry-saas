using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.StockPurchases.Common;

/// <summary>One register's worth of what a purchase owes its supplier.</summary>
/// <param name="Unit">Fine gold for the metal and for labour quoted in milyem; a currency for labour quoted in money.</param>
/// <param name="Amount">A positive magnitude, at the ledger's two decimals.</param>
public sealed record StockPurchaseDebtDto(SettlementUnit Unit, decimal Amount)
{
    internal static IReadOnlyList<StockPurchaseDebtDto> ListOf(IEnumerable<StockPurchaseLine> lines) =>
        [.. StockPurchaseDebt.Of(lines).Select(debt => new StockPurchaseDebtDto(debt.Unit, debt.Amount))];
}

/// <summary>A purchase as the list shows it: who, where, how much, and what it came to.</summary>
/// <param name="Number">The number the purchase is known by, e.g. A418.</param>
/// <param name="Grams">The weight taken in, across every line.</param>
/// <param name="FineGrams">The fine gold in those goods, before any labour.</param>
/// <param name="Debts">What the purchase created on the account, one row per register. Fixed at the purchase: a payment does not change it.</param>
/// <param name="CounterpartyBalances">Where the supplier's account stands now, one row per open register. Negative: the tenant owes; positive: the supplier owes the tenant.</param>
public sealed record StockPurchaseListItemDto(
    int Id,
    string Number,
    StockPurchaseStatus Status,
    DateTimeOffset OccurredAt,
    int CounterpartyId,
    string CounterpartyName,
    int VaultId,
    string VaultName,
    decimal Grams,
    decimal FineGrams,
    IReadOnlyList<StockPurchaseDebtDto> Debts,
    IReadOnlyList<CurrentAccountBalanceDto> CounterpartyBalances,
    string RecordedByFullName
);

/// <summary>One line of a purchase: a weight at a hallmark, and the labour it was bought at.</summary>
/// <param name="LabourRate">Labour for one gram, in LabourUnit: 0.040 for 40 milyem, 3 for three dollars a gram.</param>
/// <param name="LabourUnit">PureGoldGram when the labour was quoted in milyem, a currency when it was quoted in money.</param>
/// <param name="FineGrams">The fine gold in the goods themselves.</param>
/// <param name="LabourAmount">The labour the whole line came to, in LabourUnit.</param>
public sealed record StockPurchaseLineDto(
    int Id,
    Karat Purity,
    decimal Grams,
    int? PieceCount,
    decimal LabourRate,
    SettlementUnit LabourUnit,
    decimal FineGrams,
    decimal LabourAmount,
    string? Description
);

/// <summary>A purchase, whole: its lines, what it came to, and where the supplier's account stands now.</summary>
/// <param name="Debts">What the purchase created on the account, one row per register. Fixed at the purchase: a payment does not change it.</param>
/// <param name="CounterpartyBalances">Where the supplier's account stands now, one row per open register. Negative: the tenant owes; positive: the supplier owes the tenant.</param>
public sealed record StockPurchaseDto(
    int Id,
    string Number,
    StockPurchaseStatus Status,
    DateTimeOffset OccurredAt,
    int CounterpartyId,
    string CounterpartyName,
    int StoreId,
    int VaultId,
    string VaultName,
    string? Notes,
    string RecordedByFullName,
    DateTimeOffset? CancelledAt,
    string? CancelledByFullName,
    decimal Grams,
    decimal FineGrams,
    IReadOnlyList<StockPurchaseLineDto> Lines,
    IReadOnlyList<StockPurchaseDebtDto> Debts,
    IReadOnlyList<CurrentAccountBalanceDto> CounterpartyBalances
);

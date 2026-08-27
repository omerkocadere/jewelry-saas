using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>One fiş as the list shows it.</summary>
/// <param name="CurrentAccountAmount">
/// Positive: the customer owes. Negative: the shop owes. The one column a jeweler scans a list for.
/// </param>
public sealed record SaleDocumentListItemDto(
    int Id,
    string DocumentNo,
    SaleDocumentStatus Status,
    DateTimeOffset OccurredAt,
    int? CustomerId,
    string? CustomerName,
    string VaultName,
    DisplayCurrency Currency,
    decimal ItemsTotal,
    decimal TendersTotal,
    decimal CurrentAccountAmount,
    decimal PureGoldOut,
    decimal PureGoldIn,
    string SellerFullName
);

/// <summary>One line of what the customer took away.</summary>
/// <param name="Asset">Null for a barcoded piece — the product columns carry it instead.</param>
public sealed record SaleItemDto(
    int Id,
    int? ProductId,
    string? ProductCode,
    string? ProductName,
    ValuableRefDto? Asset,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal PureGoldGrams,
    string? Description
);

/// <summary>One line of what the customer handed over.</summary>
/// <param name="NetAmount">
/// What the shop keeps after the bank's cut. Equal to <paramref name="LineAmount"/> unless the shop
/// bore a card commission.
/// </param>
public sealed record SaleTenderDto(
    int Id,
    TenderKind TenderKind,
    ValuableRefDto Asset,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineAmount,
    decimal NetAmount,
    decimal PureGoldGrams,
    decimal? RateUsed,
    int? Instalments,
    decimal? CommissionRate,
    CommissionBearer? CommissionBearer,
    int? BankAccountId,
    string? BankAccountName,
    string? Description
);

/// <summary>A fiş in full.</summary>
public sealed record SaleDocumentDto(
    int Id,
    string DocumentNo,
    SaleDocumentStatus Status,
    DateTimeOffset OccurredAt,
    int StoreId,
    int VaultId,
    string VaultName,
    int? CustomerId,
    string? CustomerName,
    /// <summary>
    /// For the "send the fiş" button — carried here rather than fetched by the receipt screen.
    /// </summary>
    /// <remarks>
    /// It comes off the same customer row <see cref="CustomerName"/> does, so it is free. Left out,
    /// the receipt had to call <c>getCustomerById</c> for it, which is a projection over tags,
    /// special dates and measurements — three correlated subqueries, to read one string.
    /// </remarks>
    string? CustomerPhoneNumber,
    DisplayCurrency Currency,
    decimal ItemsTotal,
    decimal TendersTotal,
    decimal CurrentAccountAmount,
    /// <summary>The register the residual was carried in — the document's money, or fine grams.</summary>
    SettlementUnit CurrentAccountUnit,
    /// <summary>The figure posted to the ledger, in <paramref name="CurrentAccountUnit"/>.</summary>
    decimal CurrentAccountUnitAmount,
    /// <summary>The fine-gram price it was converted at; null when nothing was converted.</summary>
    decimal? CurrentAccountRate,
    decimal PureGoldOut,
    decimal PureGoldIn,
    string SellerFullName,
    string? Notes,
    DateTimeOffset? CancelledAt,
    string? CancelledByFullName,
    IReadOnlyList<SaleItemDto> Items,
    IReadOnlyList<SaleTenderDto> Tenders
);

/// <summary>
/// One instrument's share of a day's takings — "şu kadar nakit oluştu, şu kadar banka havalesi".
/// </summary>
/// <param name="Net">
/// After card commission the shop bore. The number that actually reaches the shop, and the one that
/// differs from <paramref name="Amount"/> only for cards.
/// </param>
public sealed record TenderTotalDto(TenderKind TenderKind, int LineCount, decimal Amount, decimal Net);

/// <summary>What a drawer took in over a period, and how.</summary>
/// <param name="Currency">
/// The money every figure below is in — the tenant's preferred currency, which the query also
/// filtered the documents by. Summing fişler written in different currencies would add magnitudes
/// that share no unit, so documents in another currency are not in these totals at all.
/// </param>
/// <param name="OtherCurrencyDocumentCount">
/// Completed documents the money totals exclude because they are written in another currency. The
/// screen shows this remainder rather than silently thinning the day; the fiş list still holds
/// every document, and the gram columns span them all.
/// </param>
/// <param name="PureGoldIn">
/// Fine gold the shop bought over the period — across EVERY document, whatever its currency: grams
/// are one unit. A jeweler reads this before the lira total: it is the position, and the lira is
/// only what it cost.
/// </param>
public sealed record SalesSummaryDto(
    DateOnly From,
    DateOnly To,
    DisplayCurrency Currency,
    int DocumentCount,
    int OtherCurrencyDocumentCount,
    decimal ItemsTotal,
    decimal TendersTotal,
    decimal CurrentAccountAmount,
    decimal PureGoldIn,
    decimal PureGoldOut,
    IReadOnlyList<TenderTotalDto> ByTender
);

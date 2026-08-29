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
/// <param name="LineAmount">
/// What this line settles of the fiş — what the shop actually received on it. Short of
/// <paramref name="ChargedAmount"/> by the bank's cut on any commissioned card, because the cut never
/// arrived.
/// </param>
/// <param name="ChargedAmount">
/// What the terminal was charged, which is what the customer's card statement will say.
/// <paramref name="ChargedAmount"/> − <paramref name="LineAmount"/> is the commission, and
/// <paramref name="CommissionBearer"/> says who agreed to carry it.
/// </param>
/// <param name="NetAmount">
/// What the shop keeps after the bank's cut. Equal to <paramref name="LineAmount"/> on every line
/// written since the fiş began settling at the net — see <c>SaleDocumentTender.NetAmount</c> for why
/// both survive. One equation ties them together: <c>SaleDocumentTender.SettleCard</c>.
/// </param>
public sealed record SaleTenderDto(
    int Id,
    TenderKind TenderKind,
    ValuableRefDto Asset,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineAmount,
    decimal ChargedAmount,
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
/// Where one instrument's money landed — a single account's share of that instrument's takings.
/// </summary>
/// <param name="BankAccountId">
/// Null for lines booked before the card tender was made to name its terminal. Kept as a row rather
/// than dropped: the accounts have to sum to the instrument's own total, or the reader is left
/// subtracting to find out how much the breakdown failed to explain.
/// </param>
/// <param name="BankAccountName">
/// Null alongside a null id, and also when the account has since been removed — the figures are what
/// this answers for, and a missing name does not make the money less real.
/// </param>
public sealed record TenderBankTotalDto(
    int? BankAccountId,
    string? BankAccountName,
    int LineCount,
    decimal Amount,
    decimal Charged
);

/// <summary>
/// One instrument's share of a day's takings — "şu kadar nakit oluştu, şu kadar banka havalesi".
/// </summary>
/// <param name="Amount">
/// What the lines settled — the share of the day's takings this instrument closed. Sums
/// <c>LineAmount</c>, so it reconciles against the fişler.
/// </param>
/// <param name="Charged">
/// What the terminals were actually given, which is what the bank's POS statement will say — and
/// <i>not</i> <paramref name="Amount"/>, because the fee never reached the shop. The gap between the
/// two is the day's card commission.
/// </param>
/// <param name="ByBank">
/// Which accounts this instrument's money went to, biggest first — and empty for every instrument the
/// drawer takes physically, where there is no such question. "Kart geldi" is half an answer for a
/// shop running three terminals: the reconciliation is per statement, so the split has to be too.
/// </param>
/// <remarks>
/// There is deliberately no <c>Net</c> here, though the column exists. It would equal
/// <paramref name="Amount"/> on everything written since the fiş began settling at the net, and no
/// reader wants the one thing it still says about older store-borne cards: what the shop bore is
/// answered for the whole period by <c>SalesSummaryDto.CommissionBorne</c>, which is why that scalar
/// was added. Three near-identical money fields per row is a contract that makes every future report
/// author work out which one they meant.
/// </remarks>
public sealed record TenderTotalDto(
    TenderKind TenderKind,
    int LineCount,
    decimal Amount,
    decimal Charged,
    IReadOnlyList<TenderBankTotalDto> ByBank
);

/// <summary>
/// One drawer's takings on the payment rails for the day — card and havale, split by account.
/// </summary>
/// <remarks>
/// <para>A drawer with nothing on the rails today is <b>absent</b> rather than present and empty. The
/// block leaves the card entirely when there is nothing to say, so a shop that takes no card sees
/// exactly what it saw before the block existed, and a list of empty shapes would only make the caller
/// filter them out again.</para>
/// <para><paramref name="Currency"/> is repeated per drawer rather than hoisted: it is the money every
/// figure below is read in, and a row that travelled without it could be printed under the wrong
/// symbol by a caller that only kept the list.</para>
/// </remarks>
public sealed record VaultRailTakingsDto(
    int VaultId,
    DisplayCurrency Currency,
    IReadOnlyList<TenderTotalDto> ByTender
);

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
/// <param name="CommissionBorne">
/// The bank fees the shop agreed to swallow rather than pass on. Money that was rung up and never
/// arrived — and the one figure on this screen the shop can act on, by moving the rate or the bearer.
/// <para>Answered here rather than derived on the screen: the tender rows no longer expose it. A line
/// settles at what the shop receives, whoever bore the fee, so <c>Amount − Net</c> is zero on both
/// arms and the subtraction the screen used to do now quietly returns nothing.</para>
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
    decimal CommissionBorne,
    IReadOnlyList<TenderTotalDto> ByTender
);

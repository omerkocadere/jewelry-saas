using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>One fiş as the list shows it.</summary>
/// <param name="CurrentAccountAmount">
/// Positive: the customer owes. Negative: the shop owes. Zero on every fiş that closed, which is most
/// of them — so a list draws it where a fiş left something open and nowhere else.
/// </param>
/// <param name="PureGoldOut">
/// With <paramref name="PureGoldIn"/>, the only pair here that says which way the deal went.
/// <paramref name="ItemsTotal"/> and <paramref name="TendersTotal"/> do not: on a settled fiş they are
/// equal, and they are equal on a ring sold for ₺42.000 and on a hurda bought for ₺60.000 alike,
/// because the cash the shop hands over is an item like any other. The metal is what differs.
/// </param>
/// <param name="LineCount">
/// Items and tenders together — how big the fiş is, which nothing else here says. One ring paid in
/// cash and five pieces settled four ways read identically without it.
/// </param>
/// <param name="TotalProfitPureGold">
/// What the fiş made, in grams of has — the figure the whole document exists to produce, and the one
/// an owner scans a list for.
/// <para><b><c>null</c> for anyone who may not see earnings</b>, which is every role but the admins.
/// Withheld here rather than hidden on screen: the payload is one fetch away in any browser, and this
/// endpoint is read by the counter. The card draws the metal that moved instead — a fact the seller is
/// already told by the fiş in their hand.</para>
/// </param>
/// <param name="PureGoldRate">
/// The has gram rate the document was sealed at — what an ounce of the day's news actually cost the
/// counter. <c>null</c> where the feed had nothing to say when the fiş was rung up.
/// <para>On a list it is the figure that dates every other one: two fişler an hour apart are not
/// comparable in metal until the reader knows gold moved ₺45 between them.</para>
/// </param>
/// <param name="PureGoldRateSource">
/// Where <paramref name="PureGoldRate"/> came from — the feed, or somebody at the counter who typed
/// it because the feed had nothing to say. Travels beside the rate rather than folded into it: the
/// two numbers alone cannot tell a reader which is which, and a hand-entered rate must never be
/// mistaken for the feed's. <c>null</c> exactly where <paramref name="PureGoldRate"/> is — nothing
/// sealed the document, so there is no source to name either.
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
    string SellerFullName,
    int LineCount,
    decimal? TotalProfitPureGold,
    decimal? PureGoldRate,
    PureGoldRateSource? PureGoldRateSource
);

/// <summary>One line of what the customer took away.</summary>
/// <param name="Asset">Null for a barcoded piece — the product columns carry it instead.</param>
/// <param name="CostPureGoldGrams">
/// What this line should have been worth to the shop, in grams of has — the piece's own cost for a
/// barcoded product, the shop's standard selling value for anything out of the drawer. <c>null</c>
/// when nothing could establish a basis, and <c>null</c> for a caller who may not see margins.
/// </param>
/// <param name="TargetPureGoldGrams">
/// The label figure in has: cost plus the product's target margin, snapshotted at sale time.
/// <c>null</c> on a drawer line, whose market quote already is the target.
/// </param>
/// <param name="ProfitPureGoldGrams">
/// <paramref name="RealizedPureGoldGrams"/> − <paramref name="CostPureGoldGrams"/>. What the line made.
/// </param>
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
    decimal? CostPureGoldGrams,
    decimal? TargetPureGoldGrams,
    decimal? RealizedPureGoldGrams,
    decimal? ProfitPureGoldGrams,
    string? Description
);

/// <summary>One line of what the customer handed over.</summary>
/// <param name="LineAmount">
/// What the customer agreed to pay for the goods on this line, and therefore what it settles of the
/// fiş — <c>UnitPrice × Quantity</c>, the figure the seller typed, on a card as much as on cash. A
/// commission moves the two figures below it around; it never moves this one.
/// </param>
/// <param name="ChargedAmount">
/// What the terminal was charged, which is what the customer's card statement will say. Above
/// <paramref name="LineAmount"/> on a <i>customer</i>-borne card, where the fee rides on top of the
/// goods price, and equal to it everywhere else.
/// </param>
/// <param name="NetAmount">
/// What the shop keeps once the bank has taken its cut. Below <paramref name="LineAmount"/> on a
/// <i>store</i>-borne card, where the gap is precisely the fee the shop agreed to absorb, and equal
/// to it everywhere else.
/// <para>The bank's cut is <c>ChargedAmount − NetAmount</c> on every card, whoever bore it. It is
/// <b>not</b> <c>ChargedAmount − LineAmount</c>, which is zero on exactly the store-borne lines whose
/// cost the reader went looking for. One equation ties all three together:
/// <c>SaleDocumentTender.SettleCard</c>.</para>
/// </param>
/// <param name="StandardAmount">
/// What this tender is worth at the shop's own rates, in money — "bu hurdanın standart alış değeri
/// 10.374,00 ₺". Face value for money in the document's own currency, which is why cash earns nothing.
/// </param>
/// <param name="StandardPureGoldGrams">
/// <paramref name="StandardAmount"/> in grams of has at the fiş's sealed rate — the "book" rung of
/// the earnings ladder, and what the shortfall warning is measured against.
/// <para>Computed here rather than on the screen, where it had been <c>standardAmount / rate</c> in a
/// double with its own <c>Math.round</c>: that spelling rounds negatives toward +∞ where every has
/// figure in the module rounds away from zero, so a milligram-boundary comparison against a
/// server-computed figure could fire a warning the fiş itself did not agree with.</para>
/// <para>Withheld from a seller alongside <paramref name="PureGoldValue"/>, and it has to be: divided
/// into the surviving <paramref name="StandardAmount"/> it gives back the sealed rate, which would
/// rebuild the very figure that redaction hides.</para>
/// </param>
/// <param name="PureGoldValue">
/// <paramref name="LineAmount"/> in grams of has at the fiş's sealed rate — what the money that came
/// in was worth in metal at the moment it came in.
/// </param>
/// <param name="ProfitPureGoldGrams">
/// <c>(StandardAmount − LineAmount) ÷ rate</c>: what the shop gained by taking this tender below its
/// standard value. Zero on money in the document's own currency — how a sale was paid for never moves
/// what the sale earned.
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
    decimal? StandardAmount,
    decimal? StandardPureGoldGrams,
    decimal? PureGoldValue,
    decimal? ProfitPureGoldGrams,
    decimal? RateUsed,
    int? Instalments,
    decimal? CommissionRate,
    CommissionBearer? CommissionBearer,
    int? SettlementVaultId,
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
    /// <summary>
    /// The has gram rate the whole document was sealed at. <c>null</c> means the feed had nothing to
    /// say when the fiş was rung up — the sale went through and there is simply no profit to report,
    /// which the screen says rather than printing a nought.
    /// </summary>
    decimal? PureGoldRate,
    /// <summary>
    /// Where <see cref="PureGoldRate"/> came from — the feed, or somebody at the counter who typed it
    /// because the feed had nothing to say. Kept beside the rate rather than folded into it: the fiş
    /// screen can then say "rate entered by hand" so a reader knows that fiş's profit figures rest on
    /// a number somebody typed, and a hand-entered rate can never be mistaken for the feed's.
    /// <c>null</c> exactly where <see cref="PureGoldRate"/> is.
    /// </summary>
    PureGoldRateSource? PureGoldRateSource,
    decimal CostPureGold,
    decimal TargetPureGold,
    decimal RealizedPureGold,
    decimal ItemProfitPureGold,
    decimal TenderProfitPureGold,
    decimal TotalProfitPureGold,
    /// <summary>
    /// The gold this fiş took in above what the shop booked it at — kept, not earned. Never a term of
    /// any figure above it; a screen printing the two together must say which is which.
    /// </summary>
    decimal FinenessSurplusPureGold,
    /// <summary>Lines that could not be costed and appear in none of the figures above.</summary>
    short UncostedLineCount,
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
/// <param name="SettlementVaultId">
/// Null for lines booked before the card tender was made to name its terminal. Kept as a row rather
/// than dropped: the accounts have to sum to the instrument's own total, or the reader is left
/// subtracting to find out how much the breakdown failed to explain.
/// </param>
/// <param name="BankAccountName">
/// Null alongside a null id, and also when the account has since been removed — the figures are what
/// this answers for, and a missing name does not make the money less real.
/// </param>
/// <param name="Net">
/// What this account actually received. The figure its own bank statement is reconciled against,
/// which is the whole reason the split exists — a pooled total could never give it.
/// <para>It is also what this terminal cost the shop, as <c>Amount − Net</c>: the question the
/// per-account commission sheets were built to let a jeweler ask — "which POS is the expensive one" —
/// is answered by the pair, without a third figure that would only ever repeat their difference.</para>
/// </param>
public sealed record TenderBankTotalDto(
    int? SettlementVaultId,
    string? BankAccountName,
    int LineCount,
    decimal Amount,
    decimal Charged,
    decimal Net
);

/// <summary>
/// One instrument's share of a day's takings — "şu kadar nakit oluştu, şu kadar banka havalesi".
/// </summary>
/// <param name="Amount">
/// What the lines settled — the share of the day's takings this instrument closed. Sums
/// <c>LineAmount</c>, so it reconciles against the fişler.
/// </param>
/// <param name="Charged">
/// What the terminals were actually given, which is what the bank's POS statement will say. Above
/// <paramref name="Amount"/> by whatever the customers agreed to pay on top of the goods.
/// </param>
/// <param name="Net">
/// What the banks actually deposited — <paramref name="Charged"/> less their cut. Short of
/// <paramref name="Amount"/> by exactly the fees the shop absorbed, which is why no separate
/// "commission borne" figure rides beside it: <c>Amount − Net</c> <b>is</b> that number, per
/// instrument and per account alike. A customer-borne card leaves the two equal, so the subtraction
/// picks out the store-borne lines by itself and the bearer never has to travel on a total.
/// </param>
/// <param name="ByBank">
/// Which accounts this instrument's money went to, biggest first — and empty for every instrument the
/// drawer takes physically, where there is no such question. "Kart geldi" is half an answer for a
/// shop running three terminals: the reconciliation is per statement, so the split has to be too.
/// </param>
/// <remarks>
/// <para><b>Three money figures, three different questions, and no two of them answer the third.</b>
/// <paramref name="Amount"/> ties out against the fişler, <paramref name="Charged"/> against the POS
/// statement, <paramref name="Net"/> against the deposit. A customer-borne card separates the first
/// two and leaves the last two equal; a store-borne one does the reverse. A row carrying only two of
/// them therefore answers one of those questions with silence — and which question goes unanswered
/// depends on who bore the fee, which the reader of a total cannot see.</para>
///
/// <para><b>Three, and not a fourth.</b> <paramref name="Net"/> was briefly dropped here, on the
/// reasoning that three near-identical money fields per row make every future report author guess
/// which one was meant. The instinct was right and the choice was not: <paramref name="Net"/> is the
/// one of the three nothing else implies, while what replaced it — a "commission borne" figure — is
/// exactly <c>Amount − Net</c> on every row that has ever existed. So the irreplaceable figure is
/// back and the derivable one is not, which is the same rule applied the other way round.</para>
/// </remarks>
public sealed record TenderTotalDto(
    TenderKind TenderKind,
    int LineCount,
    decimal Amount,
    decimal Charged,
    decimal Net,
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
public sealed record VaultRailTakingsDto(int VaultId, DisplayCurrency Currency, IReadOnlyList<TenderTotalDto> ByTender);

/// <summary>One kind of goods over a period — the pieces, the hurda, the sarrafiye.</summary>
/// <param name="Amount">What these lines came to in money, in the period's currency.</param>
/// <param name="PureGoldGrams">
/// The fine gold in them, at nominal fineness. <b>Zero on silver</b>, which holds none — so a screen
/// prints it only where there is something to print, or a silver counter reads as worthless.
/// </param>
public sealed record GoodsRowDto(GoodsKind Kind, int LineCount, decimal Amount, decimal PureGoldGrams);

/// <summary>One direction of goods over a period: everything sold, or everything bought.</summary>
/// <remarks>
/// <paramref name="Amount"/> and <paramref name="PureGoldGrams"/> are summed from
/// <paramref name="Rows"/> rather than aggregated separately, so the breakdown always adds up to the
/// heading above it — a total the rows contradict sends the reader hunting a line that is not missing.
/// </remarks>
public sealed record GoodsSideDto(decimal Amount, decimal PureGoldGrams, IReadOnlyList<GoodsRowDto> Rows);

/// <summary>Goods across the counter over a period, and how the shop's metal position moved.</summary>
/// <param name="NetPureGold">
/// <c>Bought − Sold</c> in fine grams: how much heavier the shop is. <b>Not a profit and not a
/// verdict</b> — a shop that sells gold runs this negative every good day.
/// </param>
/// <param name="PureGoldRate">
/// What a gram of has was rung up at over this period — the shop's own sealed rates, weighed by
/// the metal each moved. <b>The reference the two sides are read against</b>: without it, a per-side
/// rate is a price with nothing to be a price relative to. <c>null</c> when no priced metal moved.
/// <para>Never today's quote, which would judge August’s trades at September’s price the moment the
/// reader picks a range wider than a day. <c>SealedHasRate</c> holds the rule.</para>
/// </param>
public sealed record GoodsFlowDto(GoodsSideDto Sold, GoodsSideDto Bought, decimal NetPureGold, decimal? PureGoldRate);

/// <summary>What the shop was paid over a period, and how it arrived.</summary>
/// <param name="Amount">
/// Every instrument together. Sums <c>LineAmount</c>, so it reconciles against the fişler.
/// </param>
/// <param name="CommissionBorne">
/// The bank fees the shop agreed to swallow rather than pass on. Money that was rung up and never
/// arrived — and the one figure here a shop can act on, by moving the rate or the bearer.
/// <para>Exactly <c>Amount − Net</c> summed over every row in <paramref name="ByInstrument"/>, folded
/// from those rows so the headline and the breakdown beneath it cannot drift apart. A customer-borne
/// card leaves the two equal, so the subtraction picks out the store-borne lines on its own.</para>
/// </param>
/// <param name="ByInstrument">
/// Nakit, kart, havale — biggest first, each card and havale row split by the account it landed in.
/// "Kart geldi" is half an answer for a shop running three terminals: a reconciliation happens
/// against one statement at a time, so the split has to as well.
/// </param>
public sealed record MoneyReceivedDto(
    decimal Amount,
    decimal CommissionBorne,
    IReadOnlyList<TenderTotalDto> ByInstrument
);

/// <summary>What the shop handed over in money — the cash side of a hurda alımı.</summary>
/// <param name="LineCount">
/// How many separate payouts made up <paramref name="Amount"/>.
///
/// <para><b>A count and not a breakdown, because there is only ever one thing here.</b> Money leaves
/// the drawer one way, so a list under this side would repeat the figure above it under a heading.
/// The count is the part that is not a repeat: one hurda paid ₺60.000 and three paid ₺20.000 each
/// read identically without it.</para>
/// </param>
/// <remarks>
/// This is <b>not</b> a sale, and counting it as one is what made a purchase day read as double the
/// business it was — see <c>SaleFlow</c>.
/// </remarks>
public sealed record MoneyPaidDto(decimal Amount, int LineCount);

/// <summary>Money across the counter over a period.</summary>
/// <param name="Net">
/// Received − paid. Negative on a buying day, which is a fact about the day and not a fault in it.
/// </param>
/// <param name="OnAccount">
/// What is still owed either way after the period's fişler: positive, the customers owe the shop.
/// </param>
public sealed record MoneyFlowDto(MoneyReceivedDto Received, MoneyPaidDto Paid, decimal Net, decimal OnAccount);

/// <summary>What crossed a counter over a period — money on one side, goods on the other.</summary>
/// <param name="Currency">
/// The money every figure here is in — the tenant's preferred currency, which the query also filtered
/// the documents by. Summing fişler written in different currencies would add magnitudes that share
/// no unit.
/// </param>
/// <param name="OtherCurrencyDocumentCount">
/// Completed documents excluded because they are written in another currency. The screen shows this
/// remainder rather than silently thinning the period; the fiş list still holds every document.
/// <para><b>One rule for the whole payload, deliberately.</b> The gram figures used to span every
/// document while the money figures did not, so a row's two numbers could be counted over different
/// sets of fişler and nothing said so. A reader cannot hold two denominators at once, and a screen
/// that asks them to is how a jeweler stops trusting all of it.</para>
/// </param>
/// <remarks>
/// <b>Money and goods, not "satış" and "tahsilat".</b> The two sides of a fiş are what the drawer gave
/// and what it took, and a purchase fills them the other way round from a sale. A day of one ring sold
/// for ₺42.000 and one hurda bought for ₺60.000 reported ₺102.000 of sales against ₺102.000 of
/// takings — two totals each holding lira and metal at once, neither of which existed. Split by
/// substance first, and the same day states four figures a jeweler recognises. See <c>SaleFlow</c>.
/// </remarks>
public sealed record SalesSummaryDto(
    DateOnly From,
    DateOnly To,
    DisplayCurrency Currency,
    int DocumentCount,
    int OtherCurrencyDocumentCount,
    MoneyFlowDto Money,
    GoodsFlowDto Goods
);

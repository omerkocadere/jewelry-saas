using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>What a fiş earned in one unit — has altın, has gümüş, or a piece's own currency.</summary>
/// <remarks>
/// Units are never added to each other: a document or a period earning in two of them carries two of
/// these, and a screen prints them side by side.
/// </remarks>
public sealed record ProfitAmountDto(SettlementUnit Unit, decimal Amount)
{
    /// <summary>A document's stored profit rows, in unit order — the order every screen prints them in.</summary>
    public static IReadOnlyList<ProfitAmountDto> ListOf(IEnumerable<SaleProfitAmount> profits) =>
        [.. profits.OrderBy(p => p.Unit).Select(p => new ProfitAmountDto(p.Unit, p.Amount))];
}

/// <summary>
/// A has figure in one metal — has altın or has gümüş — as the fiş's own legs valued it.
/// </summary>
/// <param name="Unit"><see cref="SettlementUnit.PureGoldGram"/> or <see cref="SettlementUnit.PureSilverGram"/>.</param>
/// <param name="Amount">
/// The sum of the lines' stored <c>FineValue</c>, the valuation the fiş's profit was worked out from.
/// <c>null</c> when any line behind it could not be valued — never a partial sum. A reader who may not
/// see earnings gets no entry at all (<c>EarningsConfidentiality</c>).
/// </param>
/// <remarks>
/// <b>One meaning of "has" on every screen.</b> This is the figure the profit is the difference of,
/// never the nominal fine metal a hallmark implies: a piece's has includes its işçilik, a hurda's is
/// counted at the shop's has milyem, and a screen that printed the other number beside the profit
/// would show two different "has" for the same goods.
/// </remarks>
public sealed record FineTotalDto(SettlementUnit Unit, decimal? Amount);

/// <summary>One fiş as the list shows it.</summary>
/// <param name="CurrentAccountAmount">
/// Positive: the customer owes. Negative: the shop owes. Zero on every fiş that closed, which is most
/// of them — so a list draws it where a fiş left something open and nowhere else.
/// </param>
/// <param name="PureGoldOut">
/// With <paramref name="PureGoldIn"/>, the only pair here that says which way the gold went — the
/// fine gold that physically crossed, at hallmark. <paramref name="ItemsTotal"/> and
/// <paramref name="TendersTotal"/> cannot: on a settled fiş they are equal, on a ring sold for
/// ₺42.000 and on a hurda bought for ₺60.000 alike.
/// <para><b>A direction, never a figure on screen.</b> The list reads the pair for its "Altın aldın /
/// verdin / Takas / Para" chip and prints neither number; every has a screen prints is the valuation
/// the profit was worked out from (<see cref="FineTotalDto"/>).</para>
/// </param>
/// <param name="LineCount">
/// Items and tenders together — how big the fiş is, which nothing else here says. One ring paid in
/// cash and five pieces settled four ways read identically without it.
/// </param>
/// <param name="Kind">Gold, silver or fixed-cost — the register <paramref name="Profits"/> is in.</param>
/// <param name="Profits">
/// What the fiş made, one row per unit — the figure an owner scans a list for.
/// <para><b>Empty for anyone who may not see earnings</b>, with <paramref name="IsProfitUncomputed"/>
/// null beside it. Withheld on the wire rather than hidden on screen: this endpoint is read by the
/// counter, and the payload is one fetch away in any browser.</para>
/// </param>
/// <param name="IsProfitUncomputed">
/// <c>true</c> when a leg could not be valued and the fiş reports no profit; <c>null</c> when the
/// reader may not know either way.
/// </param>
/// <param name="PureGoldRate">
/// The has gram rate the document was sealed at. <c>null</c> where the feed had nothing to say when
/// the fiş was rung up. Every role reads it — a rate is public (see <c>EarningsConfidentiality</c>).
/// <para>On a list it is the figure that dates every other one: two fişler an hour apart are not
/// comparable in metal until the reader knows gold moved ₺45 between them.</para>
/// </param>
/// <param name="PureGoldRateSource">
/// Where <paramref name="PureGoldRate"/> came from — the feed, or somebody at the counter who typed
/// it because the feed had nothing to say. <c>null</c> exactly where <paramref name="PureGoldRate"/> is.
/// </param>
/// <param name="Invoice">
/// The fiş's invoice: whether it has one, and whether this reader may issue it. <c>null</c> when there is neither an
/// invoice to show nor one to issue.
/// </param>
public sealed record SaleDocumentListItemDto(
    int Id,
    string DocumentNo,
    SaleDocumentStatus Status,
    DateTimeOffset OccurredAt,
    int? CounterpartyId,
    string? CounterpartyName,
    string VaultName,
    DisplayCurrency Currency,
    decimal ItemsTotal,
    decimal TendersTotal,
    decimal CurrentAccountAmount,
    decimal PureGoldOut,
    decimal PureGoldIn,
    string SellerFullName,
    int LineCount,
    SaleKind Kind,
    IReadOnlyList<ProfitAmountDto> Profits,
    bool? IsProfitUncomputed,
    decimal? PureGoldRate,
    PureGoldRateSource? PureGoldRateSource,
    SaleInvoiceBadgeDto? Invoice
);

/// <summary>A fiş in full.</summary>
/// <param name="CounterpartyPhoneNumber">
/// For the "send the fiş" button — carried here rather than fetched by the receipt screen. It comes off
/// the same customer row <paramref name="CounterpartyName"/> does, so it is free.
/// </param>
/// <param name="Kind">Gold, silver or fixed-cost — the register <paramref name="Profits"/> is in.</param>
/// <param name="CurrentAccountUnit">The register the residual was carried in — the document's money, or fine grams.</param>
/// <param name="CurrentAccountUnitAmount">The figure posted to the ledger, in <paramref name="CurrentAccountUnit"/>.</param>
/// <param name="CurrentAccountRate">The fine-gram price it was converted at; null when nothing was converted.</param>
/// <param name="PureGoldRate">
/// The has altın gram rate the document was sealed at. <c>null</c> when the feed had nothing to say.
/// Every role reads it — a rate is public (see <c>EarningsConfidentiality</c>).
/// </param>
/// <param name="PureGoldRateSource">
/// Where <paramref name="PureGoldRate"/> came from, so a hand-typed rate is never mistaken for the
/// feed's. <c>null</c> exactly where the rate is.
/// </param>
/// <param name="PureSilverRate">
/// The has gümüş gram rate a silver fiş was sealed at; <c>null</c> on every other kind and during an
/// outage. Every role reads it, as it does the gold one.
/// </param>
/// <param name="Profits">
/// What the fiş made, one row per unit. Empty when it could not be computed — and for a reader who
/// may not see earnings, where <paramref name="IsProfitUncomputed"/> is <c>null</c> to say so.
/// </param>
/// <param name="IsProfitUncomputed">
/// <c>true</c> when a leg could not be valued; <c>null</c> when the reader may not know either way.
/// </param>
/// <param name="Legs">
/// Everything that crossed the counter, in the order the fiş reads: what left, what arrived, and what
/// was left on the account. See <see cref="LegDto"/>.
/// </param>
/// <param name="Invoice">
/// The fiş's invoice: whether it has one, and whether this reader may issue it. <c>null</c> when there is neither an
/// invoice to show nor one to issue.
/// </param>
/// <param name="IdentificationAmountTry">
/// The fiş's value in lira as judged against the identification threshold: the larger of what the shop gave and took. Zero
/// on a fiş of a supplier's card, which is never judged.
/// </param>
/// <param name="IdentityVerified">
/// Whether the customer was identified for this fiş (kimlik tespiti). Only that — never what was recorded: the identity
/// itself is the next phase's record, with a log of who read it.
/// </param>
/// <param name="LinkedAnswer">
/// The seller's answer when earlier fişler of the customer reached the threshold together with this one; <c>null</c> when
/// they were not asked.
/// </param>
public sealed record SaleDocumentDto(
    int Id,
    string DocumentNo,
    SaleDocumentStatus Status,
    DateTimeOffset OccurredAt,
    int StoreId,
    int VaultId,
    string VaultName,
    int? CounterpartyId,
    string? CounterpartyName,
    string? CounterpartyPhoneNumber,
    DisplayCurrency Currency,
    SaleKind Kind,
    decimal ItemsTotal,
    decimal TendersTotal,
    decimal CurrentAccountAmount,
    SettlementUnit CurrentAccountUnit,
    decimal CurrentAccountUnitAmount,
    decimal? CurrentAccountRate,
    decimal? PureGoldRate,
    PureGoldRateSource? PureGoldRateSource,
    decimal? PureSilverRate,
    IReadOnlyList<ProfitAmountDto> Profits,
    bool? IsProfitUncomputed,
    string SellerFullName,
    string? Notes,
    DateTimeOffset? CancelledAt,
    string? CancelledByFullName,
    IReadOnlyList<LegDto> Legs,
    SaleInvoiceBadgeDto? Invoice,
    decimal IdentificationAmountTry,
    bool IdentityVerified,
    LinkedAnswer? LinkedAnswer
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

/// <summary>One kind of goods in one register over a period — the gold pieces, the hurda, the silver bars.</summary>
/// <param name="FineUnit">
/// The has the row is counted in: has altın for the lines of gold fişler, has gümüş for silver ones.
/// <c>null</c> for the pieces of fixed-cost fişler, which carry no has at all — their profit is money,
/// and it is on the money tiles.
/// </param>
/// <param name="Amount">What these lines came to in money, in the period's currency.</param>
/// <param name="Fine">
/// The has of these lines, as valued on their fişler. <c>null</c> when <paramref name="FineUnit"/> is,
/// when any line in the row could not be valued, and for a reader who may not see earnings.
/// </param>
/// <remarks>
/// A product row is split by register because a gold ring, a silver bracelet and a watch are three
/// different questions; one "Ürün" row adding their has would add grams of two metals.
/// </remarks>
public sealed record GoodsRowDto(
    GoodsKind Kind,
    SettlementUnit? FineUnit,
    int LineCount,
    decimal Amount,
    decimal? Fine
);

/// <summary>One direction of goods over a period: everything sold, or everything bought.</summary>
/// <param name="Fine">
/// The side's has, one entry per register its rows are in, gold first. An entry is <c>null</c> when
/// any row of that register is. Empty for a reader who may not see earnings.
/// </param>
/// <remarks>
/// <paramref name="Amount"/> and <paramref name="Fine"/> are summed from <paramref name="Rows"/> rather
/// than aggregated separately, so the breakdown always adds up to the heading above it — a total the
/// rows contradict sends the reader hunting a line that is not missing.
/// </remarks>
public sealed record GoodsSideDto(decimal Amount, IReadOnlyList<FineTotalDto> Fine, IReadOnlyList<GoodsRowDto> Rows);

/// <summary>Goods across the counter over a period, and how their has moved.</summary>
/// <param name="Net">
/// <c>Bought − Sold</c> in has, per register that moved, gold first: how much heavier in goods the shop
/// is. A register missing on one side counts as nothing crossed that way; a <c>null</c> on either side
/// makes it <c>null</c>. Empty for a reader who may not see earnings.
/// <para><b>Not the profit.</b> The day's işlem kârı also counts the has of the money taken and paid
/// out, and of what was left on account, so the two are different figures — a shop that sells gold
/// for cash runs this negative on its best days.</para>
/// </param>
public sealed record GoodsFlowDto(GoodsSideDto Sold, GoodsSideDto Bought, IReadOnlyList<FineTotalDto> Net);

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

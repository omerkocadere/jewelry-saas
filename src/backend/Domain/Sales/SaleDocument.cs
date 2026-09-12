using System.ComponentModel.DataAnnotations;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// One counter document (fiş): what the customer took away, what they handed over, and what is left
/// between them.
/// </summary>
/// <remarks>
/// <para><b>One shape for sale, purchase and both.</b> A jeweler's counter does not separate them —
/// "100.000'lik seti aldı, 30.000'lik hurda verdi, 50.000 nakit verdi" is one conversation and has to
/// be one document. Two entities would mean the residual is computed twice, from two sides, and the
/// two answers would eventually disagree. What the document turned out to be is read off
/// <see cref="Items"/> and <see cref="Tenders"/>, never stored beside them.</para>
///
/// <para><b>Not soft-deletable, on purpose.</b> A mistake is <see cref="Cancel"/>led, which writes the
/// reversing drawer movements and ledger entries. A delete would leave the drawer holding metal that
/// no document explains, and the morning count with nothing to point at.</para>
///
/// <para><b>The totals are stored, not recomputed on read.</b> They are what the two parties agreed
/// at the counter — a negotiated coin price, an agreed dollar rate — and no later change to a price
/// list may restate a closed fiş.</para>
/// </remarks>
public sealed class SaleDocument : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Human-facing number, unique per tenant and year. See <c>SaleDocumentNumber</c>.</summary>
    public string DocumentNo { get; private set; } = string.Empty;

    public SaleDocumentStatus Status { get; private set; }

    public int StoreId { get; private set; }

    /// <summary>The drawer everything physical moved through.</summary>
    public int VaultId { get; private set; }

    /// <summary>Required whenever the document does not settle — see <see cref="SaleTotals"/>.</summary>
    public int? CustomerId { get; private set; }

    /// <summary>The money every line total on this document is expressed in.</summary>
    public DisplayCurrency Currency { get; private set; }

    public decimal ItemsTotal { get; private set; }

    public decimal TendersTotal { get; private set; }

    /// <summary>
    /// What was left on the current account, <b>in the document's own money</b>. Positive: the
    /// customer owes. Negative: the shop owes.
    /// </summary>
    /// <remarks>
    /// This is the balance invariant — <c>ItemsTotal − TendersTotal</c> — and it stays money whatever
    /// the debt was actually carried in. <see cref="CurrentAccountUnitAmount"/> is what the ledger
    /// was debited.
    /// </remarks>
    public decimal CurrentAccountAmount { get; private set; }

    /// <summary>
    /// The register the customer's account was debited in — the document's own currency, or grams of
    /// fine metal.
    /// </summary>
    /// <remarks>
    /// <para><b>A gold debt carried in lira is a different deal from one carried in grams</b>, and a
    /// jeweler chooses between them out loud: "kalan 20 gram olsun". Metal that moves is what both
    /// sides are exposed to, so carrying the residual in grams is the ordinary way a gold sale goes
    /// on account — which is the whole reason a current account has more than one register.</para>
    /// </remarks>
    public SettlementUnit CurrentAccountUnit { get; private set; }

    /// <summary>
    /// The figure actually posted to the ledger, in <see cref="CurrentAccountUnit"/>. Same sign as
    /// <see cref="CurrentAccountAmount"/>, and equal to it when the unit is the document's money.
    /// </summary>
    /// <remarks>
    /// Stored rather than recomputed from <see cref="CurrentAccountRate"/> on read: a rounded
    /// division re-run later is a second answer to a question the two parties already settled, and
    /// the ledger's own entry would then disagree with the fiş that produced it.
    /// </remarks>
    public decimal CurrentAccountUnitAmount { get; private set; }

    /// <summary>
    /// Price of one gram of fine metal at the moment of conversion; <c>null</c> when nothing was
    /// converted. Negotiated history, never re-derivable.
    /// </summary>
    public decimal? CurrentAccountRate { get; private set; }

    /// <summary>Fine gold that left the shop, in grams at nominal fineness.</summary>
    public decimal PureGoldOut { get; private set; }

    /// <summary>Fine gold that came in, in grams at nominal fineness.</summary>
    public decimal PureGoldIn { get; private set; }

    // ── What the fiş earned, in fine gold. See SaleProfitTotals. ──────────────
    /// <summary>
    /// The has gram rate this document was sealed at, in <see cref="Currency"/>. Every profit figure
    /// below and on every line was computed against this one number.
    /// </summary>
    /// <remarks>
    /// <para><b>One rate for the whole fiş.</b> Asking twice would let the item side and the tender
    /// side be priced off two different instants, and the document's own arithmetic would stop adding
    /// up — for a difference of a few kuruş nobody agreed to.</para>
    ///
    /// <para><c>null</c> means the feed had nothing to say when the sale was rung up. The sale still
    /// completed: a price the two parties agreed does not depend on a rate being available, and
    /// refusing the fiş would put the counter out of business over an outage. Every profit column here
    /// is then zero and the screen says so rather than showing a nought.</para>
    /// </remarks>
    public decimal? PureGoldRate { get; private set; }

    /// <summary>
    /// Where <see cref="PureGoldRate"/> came from. <c>null</c> whenever the rate is.
    /// </summary>
    /// <remarks>
    /// So that a typed rate is never taken for one the feed gave. Every kâr figure on this fiş is
    /// computed from that number, and whoever reads them is entitled to know when they rest on a
    /// figure somebody wrote down.
    /// </remarks>
    public PureGoldRateSource? PureGoldRateSource { get; private set; }

    /// <summary>What the goods cost the shop, in grams of has.</summary>
    /// <remarks>
    /// Stored rather than read back as <c>Realized − ItemProfit</c>: that identity holds only while
    /// every line is costed, and an uncosted line lands in the first term and in neither of the others.
    /// See <see cref="UncostedLineCount"/>.
    /// </remarks>
    public decimal CostPureGold { get; private set; }

    /// <summary>What the goods were meant to fetch, in grams of has — the label figure, snapshotted.</summary>
    /// <remarks>
    /// Over the same lines as <see cref="CostPureGold"/>: a drawer line has no label and counts at its
    /// cost, so <c>Target − Cost</c> is what the labels planned and nothing else. See <c>SaleProfitTotals</c>.
    /// </remarks>
    public decimal TargetPureGold { get; private set; }

    /// <summary>What the goods actually fetched, in grams of has.</summary>
    public decimal RealizedPureGold { get; private set; }

    /// <summary>Profit from what was sold: realised less cost, over every costed item line.</summary>
    public decimal ItemProfitPureGold { get; private set; }

    /// <summary>
    /// Profit from what was taken in — a hurda bought under the shop's own milyem, a dollar taken under
    /// the market. Zero for money in the document's own currency.
    /// </summary>
    public decimal TenderProfitPureGold { get; private set; }

    /// <summary>
    /// The part of <see cref="ItemProfitPureGold"/> that came off the drawer rather than the shelf.
    /// </summary>
    /// <remarks>
    /// <para>A payout of cash the rate moved under, a çeyrek sold above what the drawer held it at.
    /// Real earnings, and the fiş counts them — but nobody labelled them, so they must not reach
    /// <c>SaleProfitTotals.TargetVariance</c>, which asks how the shop did against its own price list.
    /// </para>
    ///
    /// <para><b>Stored rather than re-derived</b>, for the reason <see cref="CostPureGold"/> is: the
    /// profit report sums it in SQL to read the variance over a period, and a per-line predicate
    /// written there would need the lines joined back in.</para>
    /// </remarks>
    public decimal DrawerProfitPureGold { get; private set; }

    /// <summary>
    /// The gold this fiş took in above what the shop booked it at — the milyem it keeps and has not
    /// earned. Zero on a fiş that took in no metal.
    /// </summary>
    /// <remarks>
    /// <para><b>Not part of any profit figure here, and never to be added to one.</b>
    /// <see cref="TenderProfitPureGold"/> is what the counter negotiated below the shop's own
    /// standard, and it is money the moment the fiş closes. This is the gap between that standard and
    /// the hallmark, which earns nothing until the metal leaves and which meanwhile covers the
    /// refinery and the assay — a shop that counted it as profit would be spending the same milyem on
    /// its margin and on its losses.</para>
    ///
    /// <para><b>Stored rather than derived from the tenders</b>, for the reason
    /// <see cref="UncostedLineCount"/> is: the profit report reads document columns and never joins to
    /// the lines, which is what keeps a month's headline one grouped read.</para>
    /// </remarks>
    public decimal FinenessSurplusPureGold { get; private set; }

    /// <summary>
    /// Lines this document could not cost, and which therefore appear in none of the figures above.
    /// </summary>
    /// <remarks>
    /// Carried here so a report can say "3 lines are not in this number" without joining to the lines
    /// to discover it — and so that a small profit is never read as a complete one.
    /// </remarks>
    public short UncostedLineCount { get; private set; }

    /// <summary>Every source of profit on this fiş, added up.</summary>
    /// <remarks>
    /// Derived rather than stored, unlike <see cref="CostPureGold"/>: both terms exclude exactly the
    /// same lines, so the addition has no hole to fall into.
    /// </remarks>
    public decimal TotalProfitPureGold => ItemProfitPureGold + TenderProfitPureGold;

    /// <summary>When the deal was struck — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public int? SellerId { get; private set; }

    /// <summary>Snapshot of the seller's name, so the fiş survives them leaving.</summary>
    public string SellerFullName { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public int? CancelledByUserId { get; private set; }

    public string? CancelledByFullName { get; private set; }

    /// <summary>Guards the cancel: two sellers may hit it at once from two phones.</summary>
    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    public ICollection<SaleDocumentItem> Items { get; private set; } = [];

    public ICollection<SaleDocumentTender> Tenders { get; private set; } = [];

    private SaleDocument() { }

    /// <exception cref="InvalidOperationException">
    /// The document does not settle and names no customer. Veresiye with nobody's name on it is a
    /// debt the shop cannot collect; the handler returns a field error long before this, and this is
    /// the invariant behind it.
    /// </exception>
    public static SaleDocument Complete(
        string documentNo,
        int storeId,
        int vaultId,
        int? customerId,
        DisplayCurrency currency,
        SaleTotals totals,
        LedgerResidual residual,
        SaleProfitTotals profit,
        SaleDocumentContext context,
        string? notes = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentNo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(storeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        if (!totals.IsSettled && customerId is null)
        {
            throw new InvalidOperationException(
                $"A document leaving {totals.CurrentAccountAmount} on account must name a customer."
            );
        }

        // A settled fiş leaves nothing to carry, so a unit choice on one is a decision about nothing —
        // and a stored register with no entry behind it is the first thing to mislead a statement.
        if (totals.IsSettled && residual.Amount != 0m)
        {
            throw new InvalidOperationException(
                $"A settled document cannot carry {residual.Amount} on account."
            );
        }

        return new SaleDocument
        {
            DocumentNo = documentNo,
            Status = SaleDocumentStatus.Completed,
            StoreId = storeId,
            VaultId = vaultId,
            CustomerId = customerId,
            Currency = currency,
            ItemsTotal = totals.ItemsTotal,
            TendersTotal = totals.TendersTotal,
            CurrentAccountAmount = totals.CurrentAccountAmount,
            CurrentAccountUnit = residual.Unit,
            CurrentAccountUnitAmount = residual.Amount,
            CurrentAccountRate = residual.RateUsed,
            PureGoldOut = totals.PureGoldOut,
            PureGoldIn = totals.PureGoldIn,
            PureGoldRate = profit.PureGoldRate,
            PureGoldRateSource = profit.RateSource,
            CostPureGold = profit.Cost,
            TargetPureGold = profit.Target,
            RealizedPureGold = profit.Realized,
            ItemProfitPureGold = profit.ItemProfit,
            DrawerProfitPureGold = profit.DrawerProfit,
            TenderProfitPureGold = profit.TenderProfit,
            FinenessSurplusPureGold = profit.FinenessSurplus,
            UncostedLineCount = profit.UncostedLineCount,
            OccurredAt = context.OccurredAt,
            SellerId = context.SellerId,
            SellerFullName = context.SellerFullName,
            Notes = notes,
        };
    }

    /// <summary>The document's own arithmetic, for a caller that needs to reverse it.</summary>
    public SaleTotals Totals => new(ItemsTotal, TendersTotal, PureGoldOut, PureGoldIn);

    /// <summary>
    /// Marks the fiş reversed. The caller writes the opposing movements.
    /// </summary>
    /// <returns>
    /// <c>false</c> when it was already cancelled — a race between two phones, not a programming
    /// error, and the handler turns it into a 409. Returning false rather than throwing is what stops
    /// a second set of reversing movements from reaching the drawer.
    /// </returns>
    public bool Cancel(DateTimeOffset at, int? userId, string userFullName)
    {
        if (Status == SaleDocumentStatus.Cancelled)
            return false;

        Status = SaleDocumentStatus.Cancelled;
        CancelledAt = at;
        CancelledByUserId = userId;
        CancelledByFullName = userFullName;
        return true;
    }
}

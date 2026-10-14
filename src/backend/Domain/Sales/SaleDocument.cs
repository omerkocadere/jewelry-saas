using System.ComponentModel.DataAnnotations;
using KuyumSmart.Domain.Compliance;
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
/// two answers would eventually disagree. Whether it was a sale or a purchase is read off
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
    public int? CounterpartyId { get; private set; }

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

    // ── What the fiş is, and what it earned ───────────────────────────────────
    /// <summary>
    /// The register this document balances in, and therefore what <see cref="Profits"/> is a number of.
    /// </summary>
    /// <remarks>
    /// Stored rather than read back off the lines, unlike <see cref="Totals"/>: it is what
    /// <c>SaleKinds.Of</c> decided at the counter over every leg including the residual, and a reader
    /// re-deriving it from the items alone would call a fiş of nothing but banknotes a gold one for
    /// the right reason and a silver-residual one for the wrong one.
    /// </remarks>
    public SaleKind Kind { get; private set; }

    /// <summary>
    /// What this fiş earned: one row per unit, and never two units added together.
    /// </summary>
    /// <remarks>
    /// One row on a metal fiş — has altın or has gümüş — and one per cost currency on a fixed-cost
    /// one, because a basket holding a 100 € watch and a ₺50 chain earned both and neither converts
    /// into the other. <b>Empty means the figure could not be computed</b>, which
    /// <see cref="IsProfitUncomputed"/> says out loud; empty never means zero.
    /// </remarks>
    public ICollection<SaleProfitAmount> Profits { get; private set; } = [];

    /// <summary>
    /// A leg of this fiş could not be valued, so it reports no profit at all.
    /// </summary>
    /// <remarks>
    /// <para><b>A flag rather than an inference from an empty collection</b>, because the two are read
    /// in SQL: the profit report counts these documents over a period without joining to the rows, and
    /// "how many of the week's fişler have no figure" is the sentence that stops a quiet week being
    /// read as a bad one.</para>
    ///
    /// <para>The sale itself always completes. A price two parties agreed does not depend on a feed
    /// being up, and refusing the fiş would close the counter over an outage.</para>
    /// </remarks>
    public bool IsProfitUncomputed { get; private set; }

    /// <summary>
    /// The has altın gram rate this document was sealed at, in <see cref="Currency"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>One rate for the whole fiş.</b> Asking twice would let the item side and the tender
    /// side be priced off two different instants, and the document's own arithmetic would stop adding
    /// up — for a difference of a few kuruş nobody agreed to.</para>
    ///
    /// <para>Sealed on every kind of fiş, not only a gold one: it is what dates the document, and the
    /// Kasa screen reads a drawer in has altın whatever was sold. <c>null</c> when the feed had
    /// nothing to say.</para>
    /// </remarks>
    public decimal? PureGoldRate { get; private set; }

    /// <summary>
    /// Where <see cref="PureGoldRate"/> came from. <c>null</c> whenever the rate is.
    /// </summary>
    /// <remarks>
    /// So that a typed rate is never taken for one the feed gave. Whoever reads a figure computed from
    /// that number is entitled to know when it rests on one somebody wrote down.
    /// </remarks>
    public PureGoldRateSource? PureGoldRateSource { get; private set; }

    /// <summary>
    /// The has gümüş gram rate, sealed on a silver fiş and on nothing else.
    /// </summary>
    /// <remarks>
    /// The rate a silver document's every money leg was converted at. There is nowhere at the counter
    /// to type one — the entry field quotes has altın and nothing else — so a silver fiş rung up while
    /// the feed was silent carries <c>null</c> here and reports no profit rather than a guessed one.
    /// </remarks>
    public decimal? PureSilverRate { get; private set; }

    /// <summary>
    /// What this fiş left on the customer's account, in the document's own metal.
    /// </summary>
    /// <remarks>
    /// <para><b>Signed the way the ledger signs:</b> positive is a receivable, which is has arriving,
    /// and negative is a payable, which is has leaving. Sealed at the moment of the fiş, because a
    /// debt is settled months later at whatever gold costs then and that later story must not restate
    /// this one.</para>
    ///
    /// <para><c>null</c> on a fixed-cost fiş, which measures nothing in has — and on a metal fiş whose
    /// residual nobody could value, which is a missing leg and therefore an uncomputed document.</para>
    /// </remarks>
    public decimal? CurrentAccountFineValue { get; private set; }

    /// <summary>When the deal was struck — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public int? SellerId { get; private set; }

    /// <summary>Snapshot of the seller's name, so the fiş survives them leaving.</summary>
    public string SellerFullName { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public int? CancelledByUserId { get; private set; }

    public string? CancelledByFullName { get; private set; }

    /// <summary>
    /// The rate lock the basket was priced under. The counter opens one per basket, so it is also the
    /// request's idempotency key: one fiş per lock. <c>null</c> on a fiş written before the column existed.
    /// </summary>
    public Guid? RateLockId { get; private set; }

    /// <summary>The fiş's value in lira for identification: the larger of what the shop gave and took, at the fiş's rates.</summary>
    public decimal IdentificationAmountTry { get; private set; }

    public TransactionSide IdentificationSide { get; private set; }

    /// <summary>The identification threshold in force on the fiş's day.</summary>
    public decimal IdentificationThresholdTry { get; private set; }

    /// <summary>The seller's answer when earlier fişler of the customer reached the threshold together with this one.</summary>
    public LinkedAnswer? LinkedAnswer { get; private set; }

    public int? IdentityVerificationId { get; private set; }

    /// <summary>Guards the cancel: two sellers may hit it at once from two phones.</summary>
    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    public ICollection<SaleDocumentItem> Items { get; private set; } = [];

    public ICollection<SaleDocumentTender> Tenders { get; private set; } = [];

    private SaleDocument() { }

    /// <summary>
    /// Closes the fiş: attaches its legs, and folds its totals and what it earned out of them.
    /// </summary>
    /// <param name="kind">
    /// What <c>SaleKinds.Of</c> made of the whole basket — every item, every tender and, when anything
    /// is left on account, the register it is carried in. Decided by the caller because it takes the
    /// products' pricing modes, which only the handler has loaded.
    /// </param>
    /// <param name="items">What left the shop. Each carries its own has value, or its own money profit.</param>
    /// <param name="tenders">What arrived. Each carries the has of what actually landed.</param>
    /// <param name="seal">The day's rates, and what the residual came to in has.</param>
    /// <param name="rateLockId">The lock the basket was priced under — see <see cref="RateLockId"/>.</param>
    /// <remarks>
    /// <b>The totals and the profit are folded here, from the lines this method attaches.</b> Both are
    /// facts about those lines, so the only place that can state them without being handed a figure to
    /// trust is the document itself, holding both sides. A caller free to pass either in is a caller
    /// free to pass one its own lines contradict — see <see cref="SaleTotals.Of"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The document does not settle and names no customer. Veresiye with nobody's name on it is a
    /// debt the shop cannot collect; the handler returns a field error long before this, and this is
    /// the invariant behind it.
    /// </exception>
    public static SaleDocument Complete(
        string documentNo,
        int storeId,
        int vaultId,
        int? counterpartyId,
        DisplayCurrency currency,
        SaleKind kind,
        IReadOnlyCollection<SaleDocumentItem> items,
        IReadOnlyCollection<SaleDocumentTender> tenders,
        LedgerResidual residual,
        SaleSeal seal,
        SaleDocumentContext context,
        IdentificationStamp identification,
        string? notes = null,
        Guid? rateLockId = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentNo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(storeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        var totals = SaleTotals.Of(items, tenders);

        if (!totals.IsSettled && counterpartyId is null)
        {
            throw new InvalidOperationException(
                $"A document leaving {totals.CurrentAccountAmount} on account must name a customer."
            );
        }

        // A settled fiş leaves nothing to carry, so a unit choice on one is a decision about nothing —
        // and a stored register with no entry behind it is the first thing to mislead a statement.
        if (totals.IsSettled && residual.Amount != 0m)
        {
            throw new InvalidOperationException($"A settled document cannot carry {residual.Amount} on account.");
        }

        var profits = ProfitsOf(kind, items, tenders, seal);

        return new SaleDocument
        {
            DocumentNo = documentNo,
            Status = SaleDocumentStatus.Completed,
            StoreId = storeId,
            VaultId = vaultId,
            CounterpartyId = counterpartyId,
            Currency = currency,
            Kind = kind,
            ItemsTotal = totals.ItemsTotal,
            TendersTotal = totals.TendersTotal,
            CurrentAccountAmount = totals.CurrentAccountAmount,
            CurrentAccountUnit = residual.Unit,
            CurrentAccountUnitAmount = residual.Amount,
            CurrentAccountRate = residual.RateUsed,
            CurrentAccountFineValue = seal.CurrentAccountFineValue,
            PureGoldOut = totals.PureGoldOut,
            PureGoldIn = totals.PureGoldIn,
            PureGoldRate = seal.PureGoldRate,
            PureGoldRateSource = seal.PureGoldRateSource,
            PureSilverRate = seal.PureSilverRate,
            IsProfitUncomputed = profits is null,
            OccurredAt = context.OccurredAt,
            SellerId = context.SellerId,
            SellerFullName = context.SellerFullName,
            Notes = notes,
            RateLockId = rateLockId,
            IdentificationAmountTry = identification.AmountTry,
            IdentificationSide = identification.Side,
            IdentificationThresholdTry = identification.ThresholdTry,
            LinkedAnswer = identification.LinkedAnswer,
            IdentityVerificationId = identification.VerificationId,
            Items = [.. items],
            Tenders = [.. tenders],
            Profits = [.. profits ?? []],
        };
    }

    /// <summary>
    /// The one rule, applied to whichever register this fiş settles in.
    /// </summary>
    /// <returns>
    /// One row for a metal fiş, one per cost currency for a fixed-cost one, and <c>null</c> when a leg
    /// could not be valued — which is not a smaller profit but no profit at all.
    /// </returns>
    /// <remarks>
    /// <b>The residual rides on the incoming side carrying its own sign</b>, which is how a receivable
    /// is has arriving and a payable has leaving without either being a case of its own: the ledger
    /// already decided which way the debt points, and deciding again here would be a second opinion
    /// about one fact.
    /// </remarks>
    private static IReadOnlyList<SaleProfitAmount>? ProfitsOf(
        SaleKind kind,
        IReadOnlyCollection<SaleDocumentItem> items,
        IReadOnlyCollection<SaleDocumentTender> tenders,
        SaleSeal seal
    )
    {
        if (kind.ToFineMetal() is not { } metal)
            return SaleProfitMath.FixedCostProfits(items);

        return
            SaleProfitMath.Profit(
                incoming: [.. tenders.Select(tender => tender.FineValue), seal.CurrentAccountFineValue],
                outgoing: [.. items.Select(item => item.FineValue)]
            )
                is { } fine
            ? [new SaleProfitAmount(metal.ToSettlementUnit(), fine)]
            : null;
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

using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// One line of what the customer handed over — cash, a card, a transfer, or metal.
/// </summary>
/// <remarks>
/// <para><b>Two axes, both recorded.</b> <see cref="TenderKind"/> is the instrument the seller
/// pressed; the <c>ValuableRef</c> columns are what it is made of. They are not the same question: a
/// banknote and a card slip are both money, and only one of them is in the çekmece tonight.</para>
///
/// <para><b>The unit price is the negotiated number.</b> A live rate pre-fills it and nothing more —
/// "sana doları 41'den alayım" is the whole reason this column exists. <see cref="RateUsed"/> keeps
/// the market rate it was quoted from, or <c>null</c> when the price was simply typed.</para>
/// </remarks>
public sealed class SaleDocumentTender : BaseEntity<int>
{
    public int SaleDocumentId { get; }

    public TenderKind TenderKind { get; private set; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>What was handed over. Matches a drawer balance row by equality.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>Money for cash, grams for metal, pieces for coins.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>What one unit was taken at. Negotiated.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>
    /// What this line settles of the fiş, in the document's currency — and therefore what
    /// <c>SaleTotals</c> counts as taken in.
    /// </summary>
    /// <remarks>
    /// <para><b>What the shop receives, never what the terminal was given.</b> On everything but a
    /// commissioned card the two are the same number and this is simply
    /// <see cref="UnitPrice"/> × <see cref="Quantity"/>. On a card the bank keeps a cut, and the cut
    /// never arrives: a 1.000 charge whose fee the shop bears puts 900 in the shop's account, so the
    /// fiş is settled by 900 and the customer is <i>still 100 short</i> — which lands on their cari,
    /// where the shop can see it and decide what to do about it.</para>
    ///
    /// <para>This is the same rule the customer-borne case has always followed, applied to both: the
    /// line is <see cref="NetAmount"/>, and <see cref="ChargedAmount"/> is what the slip says. What
    /// the bearer decides is which of the two the seller typed — see <see cref="SettleCard"/>.</para>
    /// </remarks>
    public decimal LineAmount { get; private set; }

    /// <summary>Fine gold arriving on this line, in grams at nominal fineness. Zero for money.</summary>
    public decimal PureGoldGrams { get; private set; }

    /// <summary>The market rate the price was quoted from, or <c>null</c> when it was typed in.</summary>
    public decimal? RateUsed { get; private set; }

    // ── Card ──────────────────────────────────────────────────────────────────
    /// <summary>Instalment count; <c>1</c> or null for a single charge.</summary>
    public int? Instalments { get; private set; }

    /// <summary>Bank commission as a percentage of <see cref="ChargedAmount"/>.</summary>
    public decimal? CommissionRate { get; private set; }

    public CommissionBearer? CommissionBearer { get; private set; }

    /// <summary>
    /// What the terminal was actually charged — the figure on the customer's card statement.
    /// </summary>
    /// <remarks>
    /// <para>Equal to <see cref="LineAmount"/> on every tender but a commissioned card, where the two
    /// differ by exactly the bank's cut. The difference <c>Charged − LineAmount</c> <b>is</b> that
    /// cut, whoever agreed to bear it; <see cref="CommissionBearer"/> says who.</para>
    ///
    /// <para><b>Stored rather than re-derived</b>, for the same reason <see cref="NetAmount"/> is:
    /// <c>GetSalesSummaryQuery</c> sums it in SQL, and a <c>CASE WHEN … LineAmount/(1-Rate/100)</c>
    /// would round in the database where every other figure here rounds in C#. The usual objection to
    /// a stored derivation — that it drifts — does not apply: <see cref="CommissionRate"/> is frozen
    /// on this row, so the inputs can never move under it.</para>
    /// </remarks>
    public decimal ChargedAmount { get; private set; }

    /// <summary>
    /// What the shop ends up with once the bank has taken its cut.
    /// </summary>
    /// <remarks>
    /// <para>Equal to <see cref="LineAmount"/> on every line written since the fiş began settling at
    /// the net — the two say the same thing going forward, and this one is what says it about the
    /// past as well. Fişler written under the older rule carry a store-borne card's <i>charge</i> in
    /// <see cref="LineAmount"/>, so a query asking "what did the shop actually keep" has to read this
    /// column to get one answer that spans both. Closed documents are never rewritten: their totals
    /// and their cari postings are what the shop and the customer agreed at the time.</para>
    /// </remarks>
    public decimal NetAmount { get; private set; }

    // ── Where the money lands ─────────────────────────────────────────────
    /// <summary>
    /// The account a transfer arrived in, or the one a card settles into. Null on everything the
    /// drawer takes physically.
    /// </summary>
    public int? BankAccountId { get; private set; }

    public string? Description { get; private set; }

    private SaleDocumentTender() { }

    /// <exception cref="ArgumentException">
    /// The reference is not a valuable, or it disagrees with the instrument — a card that claims to be
    /// scrap gold has no drawer row, no fine weight and no meaning.
    /// </exception>
    public static SaleDocumentTender Take(
        TenderKind tenderKind,
        ValuableRef asset,
        decimal quantity,
        decimal unitPrice,
        decimal pureGoldGrams,
        decimal? rateUsed = null,
        SaleTenderCardTerms? card = null,
        int? bankAccountId = null,
        string? description = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        if (asset.Kind != tenderKind.ToValuableKind())
        {
            throw new ArgumentException(
                $"A {tenderKind} tender cannot be made of {asset.Kind}.",
                nameof(asset)
            );
        }

        var price = Round(unitPrice);
        // What the seller typed. On a card it is one end of the equation and the bearer says which
        // end — the charge to key into the terminal, or the sum the shop wants to be left with.
        var entered = Round(price * quantity);
        var settled = SettleCard(entered, card);

        return new SaleDocumentTender
        {
            TenderKind = tenderKind,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = quantity,
            UnitPrice = price,
            LineAmount = settled.Net,
            PureGoldGrams = pureGoldGrams,
            RateUsed = rateUsed,
            Instalments = card?.Instalments,
            CommissionRate = card?.CommissionRate,
            CommissionBearer = card?.Bearer,
            ChargedAmount = settled.Charged,
            NetAmount = settled.Net,
            BankAccountId = bankAccountId,
            Description = description,
        };
    }

    /// <summary>
    /// What the terminal is given and what the shop is left with, from the one figure the seller
    /// typed.
    /// </summary>
    /// <remarks>
    /// <para>One equation governs all of it, whoever bears the commission:</para>
    /// <code>Net = Charged × (1 − rate)</code>
    /// <para><b>The bearer decides which end the seller typed.</b> The shop bears it: what was typed
    /// is the charge, and the shop is left with less — so the fiş is short by the fee and the
    /// remainder sits on the customer's cari. The customer bears it: what was typed is the sum the
    /// shop wants, and the terminal is given more so that the shop still ends up with it.</para>
    ///
    /// <para><see cref="LineAmount"/> is <c>Net</c> either way. That is the whole point of the two
    /// arms: money the bank keeps was never received, and a fiş that counted it as taken in would
    /// close a sale the shop is still out of pocket on.</para>
    ///
    /// <para><b>Grossing up divides.</b> The bank takes its percentage of what the terminal was given,
    /// so <c>line × (1 + rate)</c> would leave the shop short by the commission on the commission —
    /// 62 kuruş on a 1.000 TL sale at 2,5%, in the one case whose entire point is that the customer is
    /// paying it. Division is the exact inverse, which is what makes the sentence true. The Angular
    /// twin is <c>cardSettlement</c> in <c>sale-draft.ts</c>, pinned to the same figures on both sides
    /// of the wire.</para>
    ///
    /// <para>A rate of 100% the customer bears has no answer — no charge is large enough to leave the
    /// shop the line — so it falls through untouched rather than dividing by zero. Both validators
    /// refuse it before it arrives, bounded by <see cref="SaleTenderCardTerms.CommissionRateCeiling"/>;
    /// this is the arithmetic staying total regardless.</para>
    /// </remarks>
    private static (decimal Charged, decimal Net) SettleCard(decimal amount, SaleTenderCardTerms? card)
    {
        if (card?.CommissionRate is not { } rate || rate <= 0)
            return (amount, amount);

        var remaining = 1 - rate / 100m;

        return card.Bearer switch
        {
            Sales.CommissionBearer.Customer when remaining > 0 => (Round(amount / remaining), amount),
            Sales.CommissionBearer.Store => (amount, Round(amount * remaining)),
            _ => (amount, amount),
        };
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

/// <summary>The card-specific part of a tender: how many months, whose commission, at what rate.</summary>
/// <remarks>
/// Grouped because they are meaningless apart — an instalment count with no bearer says nothing about
/// what the shop received — and because it keeps three nullable parameters off every non-card call.
/// </remarks>
public sealed record SaleTenderCardTerms(int Instalments, decimal? CommissionRate, CommissionBearer? Bearer)
{
    /// <summary>Longest run of instalments any Turkish bank offers on a jewellery POS.</summary>
    /// <remarks>
    /// Here rather than in a validator because two of them now bound it — the sale line and the
    /// commission sheet that pre-fills it. A sheet allowed to hold 48 taksit would offer the counter
    /// a run the fiş then refuses.
    /// </remarks>
    public const int MaxInstalments = 36;

    /// <summary>
    /// The <b>exclusive</b> ceiling on a commission rate — a rate must be below it, not at it.
    /// </summary>
    /// <remarks>
    /// <para>Exclusive because 100% has no answer on a customer-borne line: no charge is large enough
    /// to leave the shop the line, so <c>SettleCard</c> falls through untouched rather than dividing by
    /// zero. Bounding it here is what makes that fall-through unreachable rather than merely handled.</para>
    ///
    /// <para>Here for the same reason as <see cref="MaxInstalments"/>, and with more cause: the sheet
    /// refused 100 while the fiş accepted it, so a rate the counter could not be offered was still
    /// storable by typing it — and the fiş's own docblock claimed a guard the fiş did not have.</para>
    /// </remarks>
    public const decimal CommissionRateCeiling = 100m;
}

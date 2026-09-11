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
    /// <para><b>What the customer handed over for the goods</b> — always
    /// <see cref="UnitPrice"/> × <see cref="Quantity"/>, the figure the seller typed, on a card as
    /// much as on cash. A commission moves <see cref="ChargedAmount"/> and <see cref="NetAmount"/>
    /// around it; it never moves this.</para>
    ///
    /// <para><b>Not what the shop banked</b>, and that distinction is why there are three figures. A
    /// shop bearing the fee on a 1.000 ring charges the customer 1.000 and receives 975: the customer
    /// has paid in full and owes nothing, while the shop is 25 out of pocket. Settling the fiş at 975
    /// said the opposite — it put 25 on the customer's cari as a debt they never incurred, and
    /// refused the sale outright when there was no customer to put it on, which is the commonest card
    /// sale a jeweller makes. It also made the two bearers indistinguishable in practice, because the
    /// counter had to gross the charge up to close the fiş, which is precisely what "the customer
    /// bears it" means.</para>
    ///
    /// <para>The customer-borne arm is the mirror and always worked this way: the terminal is given
    /// more than the goods came to, and the excess is the fee the customer agreed to pay. It settles
    /// the goods, not the fee.</para>
    /// </remarks>
    public decimal LineAmount { get; private set; }

    /// <summary>Fine gold arriving on this line, in grams at nominal fineness. Zero for money.</summary>
    public decimal PureGoldGrams { get; private set; }

    /// <summary>The market rate the price was quoted from, or <c>null</c> when it was typed in.</summary>
    public decimal? RateUsed { get; private set; }

    // ── What taking this tender earned, in fine gold. See TenderCosting. ──────
    /// <summary>
    /// What this tender is worth at the shop's <b>own</b> rates, in money — <c>2,60 g × 0,570 × 7.000
    /// = 10.374 ₺</c> for scrap, the quote plus margin for a coin, face value for money in the
    /// document's own currency.
    /// </summary>
    /// <remarks>
    /// <para><b>Money, not has, and that asymmetry with the item side is deliberate.</b> This is the
    /// figure the seller reads on screen and negotiates against — "bu hurdanın standart alış değeri
    /// 10.374 ₺" — so it is stored in the unit it was shown in. An item's basis is the fine gold
    /// intrinsic to the piece and has no money form to be faithful to.</para>
    ///
    /// <para><c>null</c> when nothing quotes the valuable, which is what leaves the line out of the
    /// profit fold.</para>
    /// </remarks>
    public decimal? StandardAmount { get; private set; }

    /// <summary>
    /// <see cref="LineAmount"/> in grams of fine gold at the fiş's rate — what the money that came in
    /// was worth in metal at the moment it came in.
    /// </summary>
    /// <remarks>
    /// <b>The seal.</b> Twelve thousand lira taken today is 1,714 has today and something else next
    /// month; whatever the shop later makes or loses on that cash is a separate story, and it must not
    /// be allowed to restate the sale that produced it. Stamped here so it cannot be re-derived from a
    /// rate that has since moved.
    /// </remarks>
    public decimal? PureGoldValue { get; private set; }

    /// <summary>
    /// What the shop gained by taking this tender below its standard value:
    /// <c>(StandardAmount − LineAmount) ÷ rate</c>, in grams of has.
    /// </summary>
    /// <remarks>
    /// <b>Zero on money in the document's own currency, and that is the point.</b> Face value is the
    /// standard, so cash settles the fiş without earning anything — the way the sale was paid for must
    /// not move the profit on what was sold. A negotiated dollar or a hurda takes a real position and
    /// earns a real figure.
    /// </remarks>
    public decimal? ProfitPureGoldGrams { get; private set; }

    /// <summary>
    /// The gold this tender holds above what the shop booked it at, in grams of has — the milyem it
    /// keeps and has <b>not</b> earned.
    /// </summary>
    /// <remarks>
    /// <para><b>Not profit, and the distinction is the whole reason it has its own name.</b>
    /// <see cref="ProfitPureGoldGrams"/> is what the counter negotiated below the shop's own standard,
    /// which is money the moment the fiş closes. This is the gap between that standard and the
    /// hallmark — 14 ayar booked at 570 milyem arrives at 585 — and it earns nothing until the metal
    /// leaves. Until then it is what covers the refinery and the assay, so a shop that counted it
    /// twice would be spending the same milyem on its margin and on its losses.</para>
    ///
    /// <para><b>Zero for money.</b> A banknote has no hallmark to exceed its book value by, and cash
    /// in the document's own currency is worth its face on both sides of the subtraction.</para>
    ///
    /// <para>Computed rather than stored: the two figures it is made of are already on the row, and a
    /// third column holding their difference is a place for the three to disagree. The rate comes from
    /// the document because <see cref="RateUsed"/> is this asset's own quote — lira per gram of hurda,
    /// not lira per gram of has.</para>
    /// </remarks>
    public decimal FinenessSurplusPureGold(decimal? pureGoldRate) =>
        PureGoldGrams > 0m && SaleProfitMath.InPureGold(StandardAmount, pureGoldRate) is { } booked
            ? PureGoldGrams - booked
            : 0m;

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
    /// <para>Equal to <see cref="LineAmount"/> on every tender but a <i>customer</i>-borne card, where
    /// the terminal is given the fee on top of the goods. The bank's cut is always
    /// <c>Charged − <see cref="NetAmount"/></c>; <see cref="CommissionBearer"/> says whose money it
    /// was.</para>
    ///
    /// <para><b>Stored rather than re-derived</b>, for the same reason <see cref="NetAmount"/> is:
    /// <c>GetSalesSummaryQuery</c> sums it in SQL, and a <c>CASE WHEN … LineAmount/(1-Rate/100)</c>
    /// would round in the database where every other figure here rounds in C#. The usual objection to
    /// a stored derivation — that it drifts — does not apply: <see cref="CommissionRate"/> is frozen
    /// on this row, so the inputs can never move under it.</para>
    /// </remarks>
    public decimal ChargedAmount { get; private set; }

    /// <summary>
    /// What the shop ends up with once the bank has taken its cut — <c>Charged × (1 − rate)</c>.
    /// </summary>
    /// <remarks>
    /// <b>The figure that settles the fiş</b>, and therefore always equal to <see cref="LineAmount"/>;
    /// the pair is kept because one is the line's money and the other is the bank's statement, and a
    /// reader following either back should not have to know they coincide. What the shop absorbed is
    /// the gap between this and the goods price — <c>Charged − Net</c> on a store-borne card, which
    /// <c>GetSalesSummaryQuery</c> sums into <c>CommissionBorne</c> — and the fiş stands open by it
    /// until the counter collects it. Closed documents are never rewritten: their totals and their cari
    /// postings are what the shop and the customer agreed at the time.
    /// </remarks>
    public decimal NetAmount { get; private set; }

    /// <summary>
    /// How much of the valuable actually reaches one of the shop's own holdings — the figure a drawer
    /// or a bank balance moves by.
    /// </summary>
    /// <remarks>
    /// <para><b>Not <see cref="Quantity"/>, and the difference is the bank's cut.</b> A money tender's
    /// quantity is the goods figure the seller typed, because its unit price is one. On a store-borne
    /// card the bank deposits less than that, so posting the quantity would grow the balance by money
    /// that never arrived — and, worse, book those lira at the cost of the smaller sum, quietly
    /// improving the average the shop measures every payout against. On cash, on metal and on a
    /// customer-borne card the two are the same number.</para>
    ///
    /// <para><b>A ratio, not the net itself.</b> The tender's unit is not always the document's money:
    /// a hundred dollars taken at 40 ₺ is a quantity of a hundred against a line of four thousand, and
    /// fixing this to <see cref="NetAmount"/> would land four thousand dollars in a dollar drawer. The
    /// same scaling <see cref="Take"/> applies to the standard value, applied to the substance.</para>
    ///
    /// <para><b>Stored rather than derived.</b> Recovering the goods figure afterwards means reading it
    /// out of <see cref="ChargedAmount"/> or <see cref="NetAmount"/> depending on
    /// <see cref="CommissionBearer"/> — an identity that belongs to <c>SettleCard</c> and would go
    /// wrong silently the day that changes. The three money figures beside it are stored for the same
    /// reason.</para>
    /// </remarks>
    public decimal SettledQuantity { get; private set; }

    // ── Where the money lands ─────────────────────────────────────────────
    /// <summary>
    /// The account a transfer arrived in, or the one a card settles into. Null on everything the
    /// drawer takes physically.
    /// </summary>
    public int? SettlementVaultId { get; private set; }

    public string? Description { get; private set; }

    private SaleDocumentTender() { }

    /// <exception cref="ArgumentException">
    /// The reference is not a valuable, or it disagrees with the instrument — a card that claims to be
    /// scrap gold has no drawer row, no fine weight and no meaning.
    /// </exception>
    /// <param name="pricing">
    /// What the line came to and which half of it the counter agreed. On a card it is one end of the
    /// equation and the bearer says which end — the charge to key into the terminal, or the sum the
    /// shop wants to be left with.
    /// </param>
    public static SaleDocumentTender Take(
        TenderKind tenderKind,
        ValuableRef asset,
        LinePricing pricing,
        decimal pureGoldGrams,
        TenderCosting costing,
        decimal? rateUsed = null,
        SaleTenderCardTerms? card = null,
        int? bankAccountId = null,
        string? description = null
    )
    {
        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        if (asset.Kind != tenderKind.ToValuableKind())
        {
            throw new ArgumentException($"A {tenderKind} tender cannot be made of {asset.Kind}.", nameof(asset));
        }

        var settled = SettleCard(pricing.Amount, card);

        var tender = new SaleDocumentTender
        {
            TenderKind = tenderKind,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = pricing.Quantity,
            UnitPrice = pricing.UnitPrice,
            // What the bank will actually deposit. On a customer-borne card that is the figure the
            // seller typed, because the terminal was given more to cover the cut; on a store-borne one
            // it is less, and the fiş stands open by the difference.
            //
            // <b>A fiş is settled by money the shop has, not by money it was promised.</b> Closed on
            // the charge instead, ₺500 of cash counted out against a ₺500 card slip read as square
            // while the drawer was nine lira short — and on a fiş that hands over cash rather than a
            // ring there is no margin for the difference to hide inside. The counter answers it the
            // way the trade does: the customer covers the cut on the card, or hands it over in cash.
            LineAmount = settled.Net,
            // What of this line actually reaches a holding of the shop's. Scaled by the same ratio as
            // the standard value below, and for the same reason: the bank's cut is not money the shop
            // received, so it must not appear in a balance — nor set the cost of the money that did
            // arrive. Short-circuited when nothing was cut, so cash and metal keep their exact figure
            // rather than a quotient of two equal numbers.
            SettledQuantity =
                settled.Net == pricing.Amount || pricing.Amount == 0m
                    ? pricing.Quantity
                    : Round(pricing.Quantity * settled.Net / pricing.Amount),
            PureGoldGrams = pureGoldGrams,
            RateUsed = rateUsed,
            Instalments = card?.Instalments,
            CommissionRate = card?.CommissionRate,
            CommissionBearer = card?.Bearer,
            ChargedAmount = settled.Charged,
            NetAmount = settled.Net,
            SettlementVaultId = bankAccountId,
            Description = description,
        };

        // The standard follows the figure that settles. Money is worth its face, so a card that
        // deposits ₺491 of a ₺500 charge is a ₺491 tender; left at the charge while the line moved to
        // the deposit, the bank's ₺9 would arrive on the fiş as ₺9 of alım kârı — a gain on taking
        // money, which is the one thing this module promises a tender cannot report. Scaled rather
        // than re-quoted, so a card drawn in another money keeps its own conversion.
        // Guarded rather than scaled and discarded: the divisor is the figure the outer condition
        // just refused to divide by, so computing the ratio up front would be the one arrangement of
        // these three lines that throws.
        var settledCosting = costing;

        if (settled.Net != pricing.Amount && pricing.Amount != 0m && costing.StandardAmount is { } standard)
            settledCosting = costing with { StandardAmount = Round(standard * settled.Net / pricing.Amount) };

        tender.Cost(settledCosting);

        return tender;
    }

    /// <summary>
    /// Seals what this tender was worth in metal, and what taking it earned.
    /// </summary>
    /// <remarks>
    /// Derived from <see cref="LineAmount"/> — what the customer handed over for the goods — and never
    /// from <see cref="ChargedAmount"/> or <see cref="NetAmount"/>. A card fee is the shop's own cost
    /// and is reported as one (<c>CommissionBorne</c>); folding it in here would make how a sale was
    /// paid for change what the sale earned, which is the one thing this module promises it cannot.
    /// </remarks>
    private void Cost(TenderCosting costing)
    {
        StandardAmount = costing.StandardAmount;
        PureGoldValue = SaleProfitMath.InPureGold(LineAmount, costing.PureGoldRate);
        ProfitPureGoldGrams = costing.StandardAmount is { } standard
            ? SaleProfitMath.InPureGold(standard - LineAmount, costing.PureGoldRate)
            : null;
    }

    /// <summary>
    /// What the terminal is given and what the shop is left with, from the one figure the seller
    /// typed.
    /// </summary>
    /// <remarks>
    /// <para>One equation governs both arms — the bank always takes its cut of what it was given:</para>
    /// <code>Net = Charged × (1 − rate)</code>
    ///
    /// <para><b>The bearer decides which side of the goods price the fee falls on</b>, not which end
    /// the seller typed. The seller types the goods figure either way, and it is
    /// <see cref="LineAmount"/> either way:</para>
    /// <list type="bullet">
    /// <item><b>Store</b> — the terminal is given the goods price and the shop receives less. The fee
    /// is the shop's own cost, visible as <c>Charged − Net</c>.</item>
    /// <item><b>Customer</b> — the terminal is given more, so the shop still receives the goods price.
    /// The fee rides on top of what the customer agreed to pay.</item>
    /// </list>
    ///
    /// <para>So the fiş closes on exactly what was typed, and the two options differ where they should
    /// — on the customer's statement and in the shop's account — rather than in whether the sale can
    /// be completed at all.</para>
    ///
    /// <para><b>Grossing up divides.</b> The bank takes its percentage of what the terminal was given,
    /// so <c>goods × (1 + rate)</c> would leave the shop short by the commission on the commission —
    /// 62 kuruş on a 1.000 TL sale at 2,5%, in the one case whose entire point is that the customer is
    /// paying it. Division is the exact inverse, which is what makes the sentence true. The Angular
    /// twin is <c>cardSettlement</c> in <c>sale-draft.ts</c>, pinned to the same figures on both sides
    /// of the wire.</para>
    ///
    /// <para>A rate of 100% the customer bears has no answer — no charge is large enough — so it falls
    /// through untouched rather than dividing by zero. Both validators refuse it before it arrives,
    /// bounded by <see cref="SaleTenderCardTerms.CommissionRateCeiling"/>; this is the arithmetic
    /// staying total regardless.</para>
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

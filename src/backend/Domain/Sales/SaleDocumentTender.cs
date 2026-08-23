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
    public int SaleDocumentId { get; private set; }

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

    /// <summary><see cref="UnitPrice"/> × <see cref="Quantity"/>, in the document's currency.</summary>
    public decimal LineAmount { get; private set; }

    /// <summary>Fine gold arriving on this line, in grams at nominal fineness. Zero for money.</summary>
    public decimal PureGoldGrams { get; private set; }

    /// <summary>The market rate the price was quoted from, or <c>null</c> when it was typed in.</summary>
    public decimal? RateUsed { get; private set; }

    // ── Card ──────────────────────────────────────────────────────────────────
    /// <summary>Instalment count; <c>1</c> or null for a single charge.</summary>
    public int? Instalments { get; private set; }

    /// <summary>Bank commission as a percentage of <see cref="LineAmount"/>.</summary>
    public decimal? CommissionRate { get; private set; }

    public CommissionBearer? CommissionBearer { get; private set; }

    /// <summary>
    /// What the shop actually ends up with after commission. Equals <see cref="LineAmount"/> when the
    /// customer bore it, or there was none.
    /// </summary>
    public decimal NetAmount { get; private set; }

    // ── Transfer ──────────────────────────────────────────────────────────────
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
        var amount = Round(price * quantity);

        return new SaleDocumentTender
        {
            TenderKind = tenderKind,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = quantity,
            UnitPrice = price,
            LineAmount = amount,
            PureGoldGrams = pureGoldGrams,
            RateUsed = rateUsed,
            Instalments = card?.Instalments,
            CommissionRate = card?.CommissionRate,
            CommissionBearer = card?.Bearer,
            NetAmount = NetOf(amount, card),
            BankAccountId = bankAccountId,
            Description = description,
        };
    }

    /// <summary>
    /// What the shop keeps once the bank has taken its cut.
    /// </summary>
    /// <remarks>
    /// Only a commission the <b>shop</b> bears reduces it. When the customer bears it the card was
    /// charged more in the first place, so the shop still receives the line — deducting there would
    /// count the same commission twice.
    /// </remarks>
    private static decimal NetOf(decimal amount, SaleTenderCardTerms? card) =>
        card is { Bearer: Sales.CommissionBearer.Store, CommissionRate: { } rate }
            ? Round(amount * (1 - rate / 100m))
            : amount;

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

/// <summary>The card-specific part of a tender: how many months, whose commission, at what rate.</summary>
/// <remarks>
/// Grouped because they are meaningless apart — an instalment count with no bearer says nothing about
/// what the shop received — and because it keeps three nullable parameters off every non-card call.
/// </remarks>
public sealed record SaleTenderCardTerms(int Instalments, decimal? CommissionRate, CommissionBearer? Bearer);

using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// One line of what the customer is taking away.
/// </summary>
/// <param name="ProductId">A barcoded piece off the shelf. Mutually exclusive with the valuable parts.</param>
/// <param name="Quantity">Ignored for a product — a <c>Product</c> row is one physical piece.</param>
/// <param name="UnitPrice">
/// What the seller agreed. Pre-filled from <c>ValueValuableQuery</c> for a valuable and from the
/// product's own price for a barcoded piece, then overwritten as often as not.
/// </param>
/// <remarks>
/// The pure-gold weight is deliberately <b>not</b> here. It is physics, computable from the karat or
/// the coin catalog, and a client that could send it could tell the shop it received more metal than
/// it did.
/// </remarks>
public sealed record SaleItemInput(
    int? ProductId,
    ValuableKind? Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    decimal UnitPrice,
    string? Description
)
{
    internal ValuableRef? Asset => Kind is { } kind ? ValuableRef.From(kind, Currency, Purity, GoldCoinId) : null;
}

/// <summary>
/// One line of what the customer is handing over.
/// </summary>
/// <param name="UnitPrice">
/// The agreed rate: lira per gram for scrap, lira per coin for sarrafiye, lira per dollar for foreign
/// cash, and <c>1</c> for lira itself.
/// </param>
/// <remarks>
/// <see cref="SaleDocumentTender.RateUsed"/> is not here either — the handler asks
/// <c>IValuationService</c> for the market rate at the moment the fiş closes. A client-supplied rate
/// would be a record of what the shop was told it was quoted.
/// </remarks>
public sealed record SaleTenderInput(
    TenderKind TenderKind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    decimal UnitPrice,
    int? Instalments,
    decimal? CommissionRate,
    CommissionBearer? CommissionBearer,
    int? BankAccountId,
    string? Description
)
{
    internal ValuableRef Asset =>
        ValuableRef.From(TenderKind.ToValuableKind(), Currency, Purity, GoldCoinId);

    /// <summary>
    /// The card half of this tender, or <c>null</c> when it is not a card.
    /// </summary>
    /// <remarks>
    /// <para><b>The instrument decides, not the instalment count.</b> This used to require
    /// <c>Instalments</c> to be non-null, which <see cref="SaleDocumentTender.Instalments"/> itself
    /// documents as the ordinary way to spell a single charge — so the commonest card line there is
    /// arrived with terms and left without them. The rate and the bearer went with it: a 100.000 TL
    /// sale on a store-borne card at 2,5% recorded <c>NetAmount = 100.000</c>, and
    /// <c>TenderTotalDto.Net</c> — the figure that exists precisely to fall short of <c>Amount</c> by
    /// what the shop absorbed — never did.</para>
    ///
    /// <para>A null count normalises to one rather than staying null: one charge is one instalment,
    /// and a column that means "1" but reads NULL is a distinction every report has to re-learn.
    /// <c>CommissionRate</c> on a non-card tender is refused by the validator, so nothing is dropped
    /// here silently.</para>
    /// </remarks>
    internal SaleTenderCardTerms? CardTerms =>
        TenderKind == Domain.Sales.TenderKind.CreditCard
            ? new SaleTenderCardTerms(Instalments ?? 1, CommissionRate, CommissionBearer)
            : null;
}

using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// One line of what the customer is taking away.
/// </summary>
/// <param name="ProductId">A barcoded piece off the shelf. Mutually exclusive with the valuable parts.</param>
/// <param name="Quantity">Ignored for a product — a <c>Product</c> row is one physical piece.</param>
/// <param name="Basis">Which figure <paramref name="Price"/> is. Ignored for a product, whose quantity is one.</param>
/// <param name="Price">
/// What the seller agreed — a unit price, or the whole line's money under <see cref="PriceBasis.Lot"/>.
/// Pre-filled from <c>ValueValuableQuery</c> for a valuable and from the product's own price for a
/// barcoded piece, then overwritten as often as not.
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
    PriceBasis Basis,
    decimal Price,
    string? Description
)
{
    internal ValuableRef? Asset => Kind is { } kind ? ValuableRef.From(kind, Currency, Purity, GoldCoinId) : null;

    /// <summary>The line's three money figures, resolved once from the one the seller entered.</summary>
    /// <remarks>
    /// A product is one physical piece whatever quantity and basis the client sent, so its line is the
    /// price itself — the same resolution <c>SaleDocumentItem.ForProduct</c> makes.
    /// </remarks>
    internal LinePricing Pricing =>
        ProductId is null ? LinePricing.Of(Basis, Quantity, Price) : LinePricing.ForOnePiece(Price);
}

/// <summary>
/// One line of what the customer is handing over.
/// </summary>
/// <param name="Basis">Which figure <paramref name="Price"/> is — a rate, or the line's whole money.</param>
/// <param name="Price">
/// Under <see cref="PriceBasis.PerUnit"/> the agreed rate: lira per gram for scrap, lira per coin for
/// sarrafiye, lira per dollar for foreign cash, and <c>1</c> for lira itself. Under
/// <see cref="PriceBasis.Lot"/> the money the counter settled on for the line as a whole.
/// </param>
/// <remarks>
/// <b>One price, never two.</b> The pair could travel together — a rate and a total — and then the
/// server would have to police a contradiction it was handed: a client claiming 2,60 gr at 3.846,15
/// came to 999.999. Sending the basis instead leaves nothing to contradict, and
/// <see cref="LinePricing"/> derives the other figure the one way it is ever derived.
/// </remarks>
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
    PriceBasis Basis,
    decimal Price,
    SaleTenderCardInput? Card,
    int? SettlementVaultId,
    string? Description
)
{
    internal ValuableRef Asset => ValuableRef.From(TenderKind.ToValuableKind(), Currency, Purity, GoldCoinId);

    /// <summary>The line's three money figures, resolved once from the one the seller entered.</summary>
    internal LinePricing Pricing => LinePricing.Of(Basis, Quantity, Price);

    /// <summary>What the terminal is given and what lands — the figure this line settles the fiş by.</summary>
    internal CardSettlement Settlement => CardSettlement.Of(Pricing.Amount, CardTerms);

    /// <summary>
    /// The card half of this tender, or <c>null</c> when it is not a card.
    /// </summary>
    /// <remarks>
    /// <para><b>A straight lift now, not a reassembly.</b> The three fields used to arrive loose and
    /// be grouped here, which meant "a non-card carrying card terms" was a state the wire could
    /// express and six validator rules had to talk it back out of — three demanding the trio on a
    /// card, three refusing it everywhere else, each one added after a field had been accepted and
    /// dropped on the floor. Grouped on the wire it is not expressible, and one rule replaces the
    /// six.</para>
    ///
    /// <para>A null count normalises to one rather than staying null: one charge is one instalment,
    /// and a column that means "1" but reads NULL is a distinction every report has to re-learn —
    /// see <see cref="SaleDocumentTender.Instalments"/>.</para>
    /// </remarks>
    internal SaleTenderCardTerms? CardTerms =>
        Card is { } card ? new SaleTenderCardTerms(card.Instalments ?? 1, card.CommissionRate, card.Bearer) : null;
}

/// <summary>
/// What a card line adds to a tender: how many months, at what rate, borne by whom.
/// </summary>
/// <remarks>
/// The wire shape of <see cref="SaleTenderCardTerms"/>, and it exists so the grouping the domain
/// makes survives the journey. Its presence <i>is</i> "this is a card": a tender that is not one
/// carries <c>null</c> here and has nowhere to put a rate, so the fiş cannot be handed a commission
/// it would silently drop.
/// </remarks>
/// <param name="Instalments">
/// Null spells a single charge, the commonest card line there is — see
/// <see cref="SaleDocumentTender.Instalments"/>.
/// </param>
public sealed record SaleTenderCardInput(int? Instalments, decimal CommissionRate, CommissionBearer Bearer);

/// <summary>
/// What a document does to the drawer, read from its own lines and nothing else.
/// </summary>
internal static class SaleLines
{
    /// <summary>
    /// The valuables a document both gives and takes — empty for every trade there is.
    /// </summary>
    /// <remarks>
    /// <para><b>A trade gives one thing and takes another.</b> A counter that owes the customer
    /// ₺5.000 hands over ₺5.000; it never counts out ₺70.000 and takes ₺65.000 back. The gross form
    /// is not a record of anything — it is the arithmetic the seller did in their head, written onto
    /// the fiş.</para>
    ///
    /// <para><b>What it costs to let one through.</b> The drawer reads the two legs as two trades,
    /// because that is what a fiş with both of them says. The leg going out is relieved at the
    /// average the drawer already held; the leg coming back is sealed at today's rate and lifts that
    /// average by exactly what the first leg booked. The drawer ends where it started, and its
    /// position reports the difference as a realised gain. Nothing was exchanged and the day reads
    /// richer.</para>
    ///
    /// <para><b>Refused rather than netted.</b> Netting would accept the gross form and quietly post
    /// the difference, leaving a fiş whose lines no reader can trace to the drawer's — and being
    /// traceable is the whole promise of the movement ledger. It would also hide the mis-entry
    /// instead of correcting it. The net is what happened, so the net is what belongs on the fiş.</para>
    ///
    /// <para><b>Every tender counts, wherever it settles.</b> Card and transfer lines were exempt once,
    /// on the grounds that they never reach a drawer — true of the çekmece, and never the reason the
    /// rule exists. What washes is a <i>position</i>, and a position is held per tenant and per
    /// valuable with no drawer in its key: money at the shop's bank is the same <c>CASH:TRY</c> as money
    /// in the till and shares one carrying cost with it. So ₺5.000 counted out of the drawer against
    /// ₺5.000 arriving on a card leaves the shop holding what it held, to the lira, and books earnings
    /// for it — the banknote-for-banknote wash at a smaller scale, and refused as the same thing.</para>
    ///
    /// <para><b>What is not a collision:</b> two tenders. The intersection is taken between what the
    /// document <i>gives</i> and what it <i>takes</i>, so a ring paid for half in notes and half on a
    /// card — the commonest split at a counter — has nothing on the given side to pair with.</para>
    /// </remarks>
    internal static IReadOnlyList<ValuableRef> GivenAndTaken(
        IEnumerable<SaleItemInput>? items,
        IEnumerable<SaleTenderInput>? tenders
    )
    {
        var given = items?.Select(item => item.Asset).OfType<ValuableRef>().ToHashSet();

        if (given is not { Count: > 0 } || tenders is null)
            return [];

        return [.. tenders.Select(tender => tender.Asset).Where(given.Contains).Distinct()];
    }
}

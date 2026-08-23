namespace KuyumSmart.Domain.Sales;

/// <summary>
/// What a fiş turned out to be, once you look at what is on it.
/// </summary>
/// <remarks>
/// Derived from the lines, never chosen by the seller. A person made to pick "satış / alım / karma"
/// from a list will eventually pick the wrong one, and then a purchase reports as revenue.
/// </remarks>
public enum SaleDocumentKind
{
    /// <summary>Goods left the shop; the customer paid in money.</summary>
    Sale = 1,

    /// <summary>The shop bought metal and sold nothing.</summary>
    Purchase = 2,

    /// <summary>Both at once — the jeweler's "karma fiş".</summary>
    Mixed = 3,
}

/// <summary>Derives <see cref="SaleDocumentKind"/> from a document's contents.</summary>
public static class SaleDocumentKindExtensions
{
    /// <param name="hasItems">The customer took something away.</param>
    /// <param name="hasValuableTenders">
    /// The customer handed over metal — see <see cref="TenderKindExtensions.IsValuable"/>. Being paid
    /// in cash or by card is not this: every sale has tenders.
    /// </param>
    /// <exception cref="ArgumentException">Neither. Nothing bought and nothing sold is not a document.</exception>
    public static SaleDocumentKind Classify(bool hasItems, bool hasValuableTenders) =>
        (hasItems, hasValuableTenders) switch
        {
            (true, true) => SaleDocumentKind.Mixed,
            (true, false) => SaleDocumentKind.Sale,
            (false, true) => SaleDocumentKind.Purchase,
            _ => throw new ArgumentException("A document with neither items nor valuable tenders has no kind."),
        };
}

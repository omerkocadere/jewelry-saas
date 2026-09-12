namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// What a product costs the shop, and who may read it.
/// </summary>
/// <remarks>
/// <para><b>One list, one gate, every read path.</b> The three endpoints that return a product each
/// used to answer this question their own way and one of them answered it wrong: the scan path gated
/// on <c>isOwner</c> — which means "same tenant", not "is the boss" — so a seller scanning a piece
/// received its cost, its target and the margin behind both. The list and by-id paths nulled the two
/// cost figures and left <see cref="ProductBaseDto.Workmanship"/> and
/// <see cref="ProductBaseDto.ProfitMargin"/> standing, which is not a redaction: the product screen's
/// own subtitle prints the arithmetic, <c>(0,100 + 0,585) × 2,00 = 1,370</c>.</para>
///
/// <para><b>The gate is a role, never ownership.</b> A seller belongs to the tenant and still may not
/// see what the shop made on the piece in their hand — the same rule <c>ScanProductQuery</c> already
/// applied to <c>SaleOutcome</c> and to nothing else. Ownership still decides the shop's *own* facts
/// (store name, state, access warnings); it has never been the right test for money.</para>
///
/// <para><b>A field is confidential if the cost can be rebuilt from it</b>, not only if it is named
/// "cost". That is why the margin and the workmanship are on the list, and why anything added to
/// <see cref="ProductBaseDto"/> that carries what the shop paid belongs here the same day — a test
/// enumerates this set so a forgotten one fails rather than ships.</para>
///
/// <para>What replaces it for the seller is the shop's own negotiating latitude, on the POS where a
/// customer cannot read it — see
/// <c>docs/superpowers/specs/2026-09-03-seller-latitude-and-cost-confidentiality-design.md</c>.</para>
/// </remarks>
public static class ProductConfidentiality
{
    /// <summary>
    /// Strips everything that says what the piece cost, unless <paramref name="showsCost"/>.
    /// </summary>
    /// <param name="showsCost">
    /// <c>currentUser.CanSeeProductCost</c> at every call site — the boss <i>and</i> the stock
    /// officer, who prices the stock and cannot do it blind. Passed rather than read here so this
    /// stays a pure function over a DTO and can be tested without a user.
    ///
    /// <para>Named exactly, because this is a security gate and a docblock that understates one is
    /// how the next read path gets written against a narrower test than the three that exist — the
    /// inconsistent gate this class was written to remove. <c>SaleConfidentiality</c> names
    /// <c>CanSeeEarnings</c> for the same reason.</para>
    /// </param>
    /// <remarks>
    /// Applied last, after enrichment has filled the figures. Enriching conditionally instead was
    /// tried and reads as the tighter rule while being the looser one — the price calculation needs
    /// the margin whether or not the caller may see it, so the fields are computed and then removed.
    /// </remarks>
    public static void Redact(ProductBaseDto dto, bool showsCost)
    {
        if (showsCost)
            return;

        dto.CostPureGoldGrams = null;
        dto.TargetPureGoldGrams = null;
        dto.Workmanship = null;
        dto.ProfitMargin = null;
        dto.FixedCost = null;
        dto.FixedCostCurrency = null;
    }
}

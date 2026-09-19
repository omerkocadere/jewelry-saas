using KuyumSmart.Application.Assets.Common;
using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Confidentiality;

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
/// see what the shop made on the piece in their hand. Ownership still decides the shop's *own* facts
/// (store name, state, access warnings); it has never been the right test for money.</para>
///
/// <para><b>A field is confidential if the cost can be rebuilt from it</b>, not only if it is named
/// "cost". That is why the margin and the workmanship are on the list, and why
/// <see cref="ProductBaseDto.SoldFineValue"/> — a has, by name — is on it too: it is
/// <c>(işçilik + milyem) × net gram</c> sealed at the moment of sale, which divided by a weight and a
/// hallmark the same card carries gives the işçilik straight back. Anything added to
/// <see cref="ProductBaseDto"/> that carries what the shop paid belongs here the same day, and an
/// allow-list test over that shape fails until somebody decides which list it is on.</para>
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
    /// inconsistent gate this class was written to remove. <c>EarningsConfidentiality</c> names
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

        dto.FineCost = null;
        dto.SoldFineValue = null;
        dto.Workmanship = null;
        dto.ProfitMargin = null;
        dto.FixedCost = null;
        dto.FixedCostCurrency = null;
    }

    /// <summary>
    /// The Varlıklarım screen with its drawers whole and its shelves unpriced, unless
    /// <paramref name="showsCost"/>.
    /// </summary>
    /// <param name="showsCost"><c>currentUser.CanSeeProductCost</c>, as at every call site.</param>
    /// <remarks>
    /// <para><b>Why a screen about metal passes through a cost gate.</b> Since the shop settled on one
    /// has, the shelf half counts each piece at <c>net gram × (milyem + işçilik)</c> — the figure a fiş
    /// counts it at — and işçilik beside a purity and a weight <i>is</i> what the piece cost. So the same
    /// list this class applies to a product card applies here: the shelf's has, every hallmark row's has,
    /// and what fixed-cost stock was bought for.</para>
    ///
    /// <para><b>And the total with it, because arithmetic does not respect a redaction.</b>
    /// <see cref="AssetsDto.FineGoldGrams"/> is the drawers plus the shelves, and the drawers stay
    /// visible — so a caller left holding the total and one half would have the other by subtraction.
    /// <b>Withheld is <c>null</c>, never a fabricated nought</b>, for the reason
    /// <see cref="EarningsConfidentiality"/> gives: a nought is a figure no shop with stock is ever at,
    /// stated as if it were true.</para>
    ///
    /// <para><b>What a seller still reads is what the shop holds:</b> every drawer row — hurda,
    /// sarrafiye, külçe, cash — at the has the shop counts it at, the branch's own hallmark rows with their
    /// piece counts and gram weights, how many cards need finishing, and how many watches are on the shelf.
    /// None of it reconstructs the hidden half: a drawer valuable carries no işçilik to hide — the spread
    /// between its has milyemi and its hallmark is the shop's margin, which the Kasa screen shows to every
    /// role (spec §1.6) — and a hallmark group's total weight divulges no piece's işçilik, which varies
    /// piece by piece.</para>
    /// </remarks>
    public static AssetsDto Redact(AssetsDto dto, bool showsCost) =>
        showsCost
            ? dto
            : dto with
            {
                FineGoldGrams = null,
                FineSilverGrams = null,
                Shelf = dto.Shelf with
                {
                    FineCostGoldGrams = null,
                    FineCostSilverGrams = null,
                    Rows =
                    [
                        .. dto.Shelf.Rows.Select(row =>
                            row with
                            {
                                FineCostGoldGrams = null,
                                FineCostSilverGrams = null,
                            }
                        ),
                    ],
                    Fixed = dto.Shelf.Fixed with { Cost = [] },
                },
            };
}

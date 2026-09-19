using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The two fields of a sold piece's card that its sale owns until the piece comes back.
/// </summary>
/// <remarks>
/// <para><b>What the seal is, and what it is missing.</b> A sale seals the has it counted the piece at
/// — on the row in <see cref="Product.SoldFineValue"/>, on the document in
/// <c>SaleDocumentItem.FineValue</c> — and neither figure carries a register of its own. The sales
/// report reads the register <i>live</i>, off <see cref="Product.MetalType"/>, which is only equivalent
/// to reading a sealed one because the register cannot move under a sold piece. <b>This rule is what
/// makes that true</b>, and it is therefore the other half of the seal rather than a validation nicety:
/// take it away and the one-column design in <see cref="Product.SoldFineValue"/>'s own docblock stops
/// holding.</para>
///
/// <para><b>The two edits it refuses, and what each one did.</b> Both were reachable through
/// <c>PUT /products/{id}</c> with the state left at <see cref="ProductState.Sold"/> — the branch that
/// calls <see cref="Product.CorrectSalePrice"/>, which deliberately does not re-seal. By then
/// <see cref="ProductHandlerHelpers.ApplyPricingMode"/> had already rewritten the card, and nothing
/// asked.</para>
///
/// <list type="bullet">
///   <item><b>GramBased → FixedCost.</b> The register becomes <c>null</c>, so the sale's has matches
///   neither <c>MetalType == Gold</c> nor <c>== Silver</c> and silently leaves every total — while
///   <c>Unvalued</c> (<c>PricingMode == GramBased &amp;&amp; Fine == null</c>) reads <c>false</c>,
///   because the mode moved too. The report loses the figure <i>without reporting that it lost
///   anything</i>, which is the one promise it makes.</item>
///   <item><b>Gold 14K → Silver 925.</b> The has sealed at 0,585 is printed as has gümüş. No rate
///   converts one register into the other, so this is not an approximation — it is a gold sale added
///   to the silver register.</item>
/// </list>
///
/// <para><b>Refused rather than re-sealed.</b> Re-sealing would restate what March earned from the card
/// as it reads in June, which is exactly what the seal exists to prevent (see
/// <see cref="Product.CorrectSalePrice"/>). Nothing else can be honest here: the sale happened at one
/// register, and a piece whose register was typed wrong is corrected by putting it back in stock —
/// which drops the stamp, the seal and the register together — and selling it again.</para>
///
/// <para><b>And so <c>Unvalued</c> still means what it says:</b> "a gram-based sale with no has". A sold
/// gram-based row cannot become fixed-cost, so a row that sealed a figure keeps the mode that makes the
/// figure meaningful; a sold fixed-cost row cannot become gram-based, so a watch can never appear as a
/// gap. What is left under the flag is only what was always meant to be — a card nobody finished, or a
/// sale made before either seal existed.</para>
///
/// <para><b>One door, and the rule sits away from it.</b> <c>ApplyPricingMode</c> has exactly two
/// callers: <c>CreateProductCommand</c>, where there is no prior sale to contradict, and
/// <c>UpdateProductCommand</c>. Written inside that handler the rule would be invisible to the third
/// writer, and the seal's correctness is not a property of one screen. Shaped as <c>Error?</c> so a
/// caller reads <c>is { } refusal</c> — the shape <see cref="ProductSaleLookup.CustodyRefusalAsync"/>
/// uses for the other refusal a sold piece earns.</para>
/// </remarks>
internal static class SoldPieceValuationLock
{
    /// <summary>
    /// Why this save may not touch the piece's valuation basis, or <c>null</c> when it may.
    /// </summary>
    /// <remarks>
    /// <para><b>Asked only while the piece stays sold.</b> A save that takes the piece off the books
    /// clears the stamp — seal, register and all — so it is free to retype the metal in the same
    /// request; <c>ProductSaleLookup.CustodyRefusalAsync</c> is what decides whether it may un-sell the
    /// piece at all, and the two questions are independent.</para>
    ///
    /// <para><b>No query, so it costs nothing</b> — both sides are already loaded. It compares the card
    /// against what the save <i>would</i> write, through
    /// <see cref="ProductHandlerHelpers.RegisterOf"/>, so a form still carrying a stale metal under
    /// <see cref="PricingMode.FixedCost"/> is not refused for a change the writer was going to
    /// discard.</para>
    /// </remarks>
    public static Error? Refusal(Product product, IProductFormCommand request)
    {
        if (product.State != ProductState.Sold || request.State != ProductState.Sold)
            return null;

        var movesRegister = ProductHandlerHelpers.RegisterOf(request) != product.MetalType;
        var movesMode = request.PricingMode != product.PricingMode;

        return movesRegister || movesMode ? ProductErrors.SealedValuationBasis : null;
    }
}

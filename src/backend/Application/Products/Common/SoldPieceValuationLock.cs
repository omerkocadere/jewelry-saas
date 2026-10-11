using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The two fields of a sold piece's card that its sale owns until the piece comes back.
/// </summary>
/// <remarks>
/// <para><b>What the seal is, and what it is missing.</b> A sale seals the has it counted the piece at
/// twice: on the document in <c>SaleDocumentItem.FineValue</c>, whose register is the fiş's own kind and
/// which is what every sales report reads; and on the row in <see cref="Product.SoldFineValue"/>, a copy
/// for the product screens that carries no register of its own. Those screens read the register
/// <i>live</i>, off <see cref="Product.MetalType"/>, which is only equivalent to reading a sealed one
/// because the register cannot move under a sold piece. <b>This rule is what makes that true</b>, and it
/// is therefore the other half of the seal rather than a validation nicety: take it away and the
/// one-column design in <see cref="Product.SoldFineValue"/>'s own docblock stops holding.</para>
///
/// <para><b>The two edits it refuses, and what each one did.</b> Both are reachable through
/// <c>PUT /products/{id}</c> on a sold card — the form may still rename it or fix its description —
/// and <see cref="ProductHandlerHelpers.ApplyPricingMode"/> would rewrite the basis with nothing
/// re-sealing it.</para>
///
/// <list type="bullet">
///   <item><b>GramBased → FixedCost.</b> The register becomes <c>null</c>, so the card of a piece sold
///   by the gram has no metal left to print its sealed has in and shows none — while its fiş goes on
///   counting that same has as gold.</item>
///   <item><b>Gold 14K → Silver 925.</b> The has sealed at 0,585 is printed on the card as has gümüş. No
///   rate converts one register into the other, so this is not an approximation — it is a gold sale
///   shown in the silver register.</item>
/// </list>
///
/// <para><b>Refused rather than re-sealed.</b> Re-sealing would restate what March earned from the card
/// as it reads in June, which is exactly what the seal exists to prevent. Nothing else can be honest
/// here: the sale happened at one register, and a piece whose register was typed wrong is corrected by
/// putting it back in stock — cancelling its fiş, which drops the stamp, the seal and the register
/// together — and selling it again.</para>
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
    /// <para><b>Asked only of a sold piece.</b> The form cannot change the sale state at all
    /// (<see cref="ProductErrors.SaleStateNotEditable"/>), so a sold card stays sold through the save.</para>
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

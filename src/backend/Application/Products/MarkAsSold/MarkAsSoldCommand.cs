using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Products.MarkAsSold;

/// <summary>
/// Marks an Active product as Sold, recording the sale price, currency, timestamp, and seller.
/// </summary>
/// <remarks>
/// <para>
/// <b>Preconditions:</b>
/// - Product must be in <c>Active</c> state.
/// - <c>SalePrice</c> must be greater than zero.
/// </para>
/// <para>
/// <b>Effects:</b>
/// - Sets <c>State = Sold</c>.
/// - Snapshots seller identity (<c>SoldByUserId</c> + denormalised <c>SoldByUserFullName</c>) and timestamp.
/// - Persists the agreed sale price + currency. The default supplied by the UI is the live calculated
///   list price, but the user is free to override it (discount, manual rounding, etc.).
/// - Seals <see cref="Product.SoldFineValue"/> — the has the piece counted for. <b>This writes no
///   document</b>, so the product row is the only place that figure can live; without it the sales
///   report had nothing to read and counted every piece rung up here as unvalued for ever.
/// </para>
/// <para>
/// <b>Reversible:</b> Use <c>MarkAsAvailableCommand</c> to revert to Active (clears the whole stamp,
/// the seal with it — it belongs to a sale that no longer exists).
/// </para>
/// <para>
/// This is not the only way a product is sold — <c>CompleteSaleDocumentCommand</c> sells one at the
/// till. Both write the same stamp through <see cref="Product.MarkSold"/>, both report the
/// transition through <see cref="ProductSoldRecorder"/>, and both now hold the price to the shop's own
/// rules through <see cref="ProductPriceGuard"/>.
/// </para>
/// </remarks>
/// <param name="AcceptLoss">
/// The owner has been shown that this price is under what the piece cost and means it.
/// </param>
/// <remarks>
/// Only an owner can set this to any effect — staff are refused outright by the latitude and have
/// nothing to confirm. False by default, so an older client or a script cannot agree to a loss by
/// omission; the same reasoning as <c>CompleteSaleDocumentCommand.AcceptLoss</c>, and deliberately the
/// same word, because it is the same decision.
/// </remarks>
public sealed record MarkAsSoldCommand(int Id, decimal SalePrice, DisplayCurrency CurrencyCode, bool AcceptLoss = false)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class MarkAsSoldCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IExchangeRateService exchangeRates,
    ILogger<MarkAsSoldCommandHandler> logger
) : ICommandHandler<MarkAsSoldCommand>
{
    public async Task<Result> Handle(MarkAsSoldCommand request, CancellationToken cancellationToken)
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        // Store-scoped roles may only mark their own store's products sold.
        if ((currentUser.IsStoreStaff || currentUser.IsStockOfficer) && product.StoreId != currentUser.StoreId)
        {
            return Result.Failure(ProductErrors.StoreForbidden);
        }

        // Idempotent: already sold — treat as success.
        if (product.State == ProductState.Sold)
            return Result.Success();

        if (product.State != ProductState.Active)
        {
            return Result.Failure(ProductErrors.MarkAsSoldNotActive(request.Id));
        }

        // The same rules the till applies, asked at the other door. Without this the whole
        // SellerLatitudePercent control was bypassable: this endpoint is AnyTenantRole, so a seller
        // refused a lira under their floor at the counter could sell the same piece here for one lira.
        //
        // After the state checks and before the write, for the reason CompleteSaleDocumentCommand gives:
        // the price is judged against figures the piece carries, and a piece that cannot be sold at all
        // should be told so rather than quoted a floor it will never reach.
        var ruling = await ProductPriceGuard.JudgeAsync(
            context,
            currentUser,
            exchangeRates,
            product,
            request.SalePrice,
            request.CurrencyCode,
            cancellationToken
        );

        if (PriceRefusal(ruling, request) is { } refusal)
            return Result.Failure(refusal);

        product.MarkSold(
            request.SalePrice,
            request.CurrencyCode,
            DateTimeOffset.UtcNow,
            currentUser.UserId,
            currentUser.FullName
        );

        await context.SaveChangesAsync(cancellationToken);

        ProductSoldRecorder.Record(logger, product, currentUser.TenantId!.Value);

        return Result.Success();
    }

    /// <summary>What the ruling refuses this sale with, or <c>null</c> when the price may stand.</summary>
    /// <remarks>
    /// <para>The same three outcomes the till gives, so a seller meets one wording wherever they sell
    /// from: a floor quoted back at them, a flat refusal when the binding line is the cost and must not
    /// be named, and — for an owner alone — a question they may answer by resending with
    /// <c>AcceptLoss</c>.</para>
    ///
    /// <para>The loss carries <c>Index 0</c>: there is one line here and it is this product, so the
    /// index the till uses to point at a basket row has nothing to point at but itself.</para>
    /// </remarks>
    private static Error? PriceRefusal(PriceRuling ruling, MarkAsSoldCommand request) =>
        ruling switch
        {
            { Verdict: PriceVerdict.Refused, Limit: { } floor } => SaleErrors.PriceBelowSellerFloor(
                floor,
                request.CurrencyCode.ToString()
            ),
            { Verdict: PriceVerdict.Refused } => SaleErrors.PriceOutsideSellerLatitude,
            { Verdict: PriceVerdict.NeedsConfirmation, Crossed: { } crossed } when !request.AcceptLoss =>
                SaleErrors.PriceBelowCostNeedsConfirmation([
                    new LineLoss(SaleLineSide.Item, 0, request.SalePrice, crossed),
                ]),
            _ => null,
        };
}

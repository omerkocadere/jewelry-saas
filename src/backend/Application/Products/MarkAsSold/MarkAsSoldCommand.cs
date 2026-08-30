using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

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
/// </para>
/// <para>
/// <b>Reversible:</b> Use <c>MarkAsAvailableCommand</c> to revert to Active (clears all sale metadata).
/// </para>
/// <para>
/// This is not the only way a product is sold — <c>CompleteSaleDocumentCommand</c> sells one at the
/// till. Both write the same six columns through <see cref="Product.MarkSold"/> and both report the
/// transition through <see cref="ProductSoldRecorder"/>.
/// </para>
/// </remarks>
public sealed record MarkAsSoldCommand(int Id, decimal SalePrice, DisplayCurrency CurrencyCode)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class MarkAsSoldCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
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
}

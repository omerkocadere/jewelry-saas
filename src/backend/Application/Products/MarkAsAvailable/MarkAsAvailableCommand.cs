using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.MarkAsAvailable;

/// <summary>
/// Reverts a Sold product back to Active state (e.g. when a sale is cancelled or the item is returned).
/// </summary>
/// <remarks>
/// <para>
/// <b>Preconditions:</b>
/// - Product must be in <c>Sold</c> state.
/// </para>
/// <para>
/// <b>Effects:</b>
/// - Sets <c>State = Active</c>.
/// - Product becomes available for purchase again and is visible in public listings.
/// </para>
/// </remarks>
public sealed record MarkAsAvailableCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class MarkAsAvailableCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<MarkAsAvailableCommand>
{
    public async Task<Result> Handle(MarkAsAvailableCommand request, CancellationToken cancellationToken)
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        // Store-scoped roles may only revert their own store's products.
        if ((currentUser.IsStoreStaff || currentUser.IsStockOfficer) && product.StoreId != currentUser.StoreId)
        {
            return Result.Failure(ProductErrors.StoreForbidden);
        }

        // Idempotent: already active — treat as success.
        if (product.State == ProductState.Active)
            return Result.Success();

        if (product.State != ProductState.Sold)
        {
            return Result.Failure(ProductErrors.MarkAsAvailableNotSold(request.Id));
        }

        product.State = ProductState.Active;

        // Reset sale metadata so the next MarkAsSold gets a fresh snapshot — and so reports
        // do not still associate the product with a cancelled/returned transaction.
        product.SoldPrice = null;
        product.SoldCurrencyCode = null;
        product.SoldAt = null;
        product.SoldByUserId = null;
        product.SoldByUserFullName = null;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

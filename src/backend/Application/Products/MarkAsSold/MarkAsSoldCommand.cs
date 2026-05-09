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
/// </remarks>
public sealed record MarkAsSoldCommand(int Id, decimal SalePrice, DisplayCurrency CurrencyCode)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class MarkAsSoldCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<MarkAsSoldCommand>
{
    public async Task<Result> Handle(MarkAsSoldCommand request, CancellationToken cancellationToken)
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        // Idempotent: already sold — treat as success.
        if (product.State == ProductState.Sold)
            return Result.Success();

        if (product.State != ProductState.Active)
        {
            return Result.Failure(ProductErrors.MarkAsSoldNotActive(request.Id));
        }

        product.State = ProductState.Sold;
        product.SoldPrice = request.SalePrice;
        product.SoldCurrencyCode = request.CurrencyCode;
        product.SoldAt = DateTimeOffset.UtcNow;
        product.SoldByUserId = currentUser.UserId;
        product.SoldByUserFullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim();

        await context.SaveChangesAsync(cancellationToken);

        var tenantTag = new KeyValuePair<string, object?>(
            KuyumSmartTelemetry.Tags.TenantId,
            currentUser.TenantId!.Value
        );
        KuyumSmartTelemetry.Metrics.ProductsSold.Add(1, tenantTag);

        return Result.Success();
    }
}

using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.MarkAsSold;

/// <summary>
/// Marks an Active product as Sold, indicating it has been purchased by a customer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Preconditions:</b>
/// - Product must be in <c>Active</c> state.
/// </para>
/// <para>
/// <b>Effects:</b>
/// - Sets <c>State = Sold</c>.
/// - Product remains scannable via QR code and displays a "Sold" indicator to visitors.
/// - Product remains in the owner's inventory view for historical reporting.
/// </para>
/// <para>
/// <b>Reversible:</b> Use <c>MarkAsAvailableCommand</c> to revert to Active (e.g. sale cancelled).
/// </para>
/// </remarks>
public sealed record MarkAsSoldCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class MarkAsSoldCommandHandler(IApplicationDbContext context) : ICommandHandler<MarkAsSoldCommand>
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

        await context.SaveChangesAsync(cancellationToken);

        KuyumSmartTelemetry.Metrics.ProductsSold.Add(1);

        return Result.Success();
    }
}

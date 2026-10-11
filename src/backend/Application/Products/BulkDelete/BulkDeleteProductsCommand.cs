using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.BulkDelete;

public sealed record BulkDeleteProductsCommand(IReadOnlyList<int> ProductIds)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped,
        IOpenToSuperAdmin,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class BulkDeleteProductsCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<BulkDeleteProductsCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        BulkDeleteProductsCommand request,
        CancellationToken cancellationToken
    )
    {
        // Load active products that match the requested IDs.
        // Skip products already in Deleted state (already in trash) — not an error.
        // Global tenant query filter scopes results to the current user's tenant automatically.
        var products = await context
            .Products.Where(p => request.ProductIds.Contains(p.Id) && p.State != ProductState.Deleted)
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();

        foreach (var product in products)
        {
            // Move to trash (Deleted state) — NOT yet soft deleted.
            // IsDeleted remains false so the user can restore within 30 days.
            // SoftDeleteInterceptor sets IsDeleted=true only on permanent deletion.
            product.State = ProductState.Deleted;
            product.TrashedAt = now;
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}

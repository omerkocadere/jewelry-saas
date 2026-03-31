using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.EmptyTrash;

public sealed record EmptyTrashCommand(int? StoreId = null)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class EmptyTrashCommandHandler(IApplicationDbContext context, ImageCleanupOrchestrator imageCleanup)
    : ICommandHandler<EmptyTrashCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        EmptyTrashCommand request,
        CancellationToken cancellationToken
    )
    {
        // Load all trashed products for the tenant, optionally filtered by store.
        // Products in trash have State == Deleted but IsDeleted == false,
        // so they pass the soft-delete filter naturally. Global tenant filter provides isolation.
        var query = context.Products.Include(p => p.Images).Where(p => p.State == ProductState.Deleted);

        if (request.StoreId.HasValue)
        {
            query = query.Where(p => p.StoreId == request.StoreId.Value);
        }

        var products = await query.ToListAsync(cancellationToken);

        if (products.Count == 0)
        {
            return Result.Success(new BulkDeleteResultDto(0));
        }

        // Collect ALL image keys before clearing collections
        var allImageKeys = products.SelectMany(p => p.Images.Select(i => i.ImageKey)).ToList();

        // Clear images and remove products in a single transaction
        foreach (var product in products)
        {
            product.Images.Clear();
        }

        context.Products.RemoveRange(products);

        // Commit DB transaction FIRST
        await context.SaveChangesAsync(cancellationToken);

        // Delete images from S3 AFTER successful DB transaction
        await imageCleanup.DeleteAndQueueFailuresAsync(allImageKeys, "EmptyTrash", cancellationToken);

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}

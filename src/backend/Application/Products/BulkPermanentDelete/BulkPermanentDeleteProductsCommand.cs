using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.BulkPermanentDelete;

public sealed record BulkDeleteResultDto(int DeletedCount);

public sealed record BulkPermanentDeleteProductsCommand(List<int> ProductIds)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class BulkPermanentDeleteProductsCommandHandler(
    IApplicationDbContext context,
    ImageCleanupOrchestrator imageCleanup
) : ICommandHandler<BulkPermanentDeleteProductsCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        BulkPermanentDeleteProductsCommand request,
        CancellationToken cancellationToken
    )
    {
        // Load all products that are in trash and match the requested IDs.
        // Products in trash have State == Deleted but IsDeleted == false,
        // so they pass the soft-delete filter naturally. Global tenant filter provides isolation.
        var products = await context
            .Products.Include(p => p.Images)
            .Where(p => request.ProductIds.Contains(p.Id) && p.State == ProductState.Deleted)
            .ToListAsync(cancellationToken);

        // Fail-fast: if any requested product is not found in trash, reject the entire operation
        if (products.Count != request.ProductIds.Count)
        {
            var foundIds = products.Select(p => p.Id).ToHashSet();
            var missingIds = request.ProductIds.Where(id => !foundIds.Contains(id));
            return Result.Failure<BulkDeleteResultDto>(ProductErrors.BulkPermanentDeleteNotAllInTrash(missingIds));
        }

        // Collect ALL image keys before clearing collections
        var allImageKeys = products.SelectMany(p => p.Images.Select(i => i.ImageKey)).ToList();

        // Clear images and remove products in a single transaction
        foreach (var product in products)
        {
            product.Images.Clear();
        }

        context.Products.RemoveRange(products);

        // Commit DB transaction FIRST — if this fails, S3 remains untouched
        await context.SaveChangesAsync(cancellationToken);

        // Delete images from S3 AFTER successful DB transaction
        await imageCleanup.DeleteAndQueueFailuresAsync(
            allImageKeys,
            $"BulkDelete {products.Count} products",
            cancellationToken
        );

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}

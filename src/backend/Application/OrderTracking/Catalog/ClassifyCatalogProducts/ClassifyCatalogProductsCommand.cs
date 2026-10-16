using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Catalog.ClassifyCatalogProducts;

/// <summary>
/// The same classification for many products at once — tick fourteen necklaces, make them Kolye › Tasma, Çizim. Only
/// what is given changes: a kind, groups to add, stock or drawing.
/// </summary>
/// <param name="KindId">The kind to give them. A product moved to another kind leaves the groups of its old one.</param>
/// <param name="AddGroupIds">Groups to add, kept alongside the ones they have — of the products' kind.</param>
public sealed record ClassifyCatalogProductsCommand(
    IReadOnlyList<int> ProductIds,
    int? KindId,
    IReadOnlyList<int>? AddGroupIds,
    CatalogFulfilment? Fulfilment
) : ICommand, ITenantScoped;

internal sealed class ClassifyCatalogProductsCommandHandler(IApplicationDbContext context)
    : ICommandHandler<ClassifyCatalogProductsCommand>
{
    public async Task<Result> Handle(ClassifyCatalogProductsCommand request, CancellationToken cancellationToken)
    {
        var ids = request.ProductIds.Distinct().ToList();
        var products = await context
            .OrderCatalogProducts.Include(p => p.Groups)
            .Where(p => ids.Contains(p.Id))
            .ToListAsync(cancellationToken);
        if (products.Count != ids.Count)
            return Result.Failure(OrderTrackingErrors.ProductNotFound);

        var adding = (request.AddGroupIds ?? []).Distinct().ToList();
        var groupKinds = await context
            .OrderProductGroups.Select(g => new { g.Id, g.KindId })
            .ToDictionaryAsync(g => g.Id, g => g.KindId, cancellationToken);
        if (
            request.KindId is { } kind
            && !await context.OrderProductKinds.AnyAsync(k => k.Id == kind, cancellationToken)
        )
            return Result.Failure(OrderTrackingErrors.KindNotFound);

        foreach (var product in products)
        {
            var kindId = request.KindId ?? product.KindId;
            if (adding.Any(g => !groupKinds.TryGetValue(g, out var groupKind) || groupKind != kindId))
                return Result.Failure(OrderTrackingErrors.GroupNotFound);

            // Groups of another kind go with the old kind; the ones asked for are added.
            var keep = product.Groups.Select(g => g.GroupId).Where(g => groupKinds.GetValueOrDefault(g) == kindId);
            product.Classify(
                kindId,
                [.. keep.Union(adding)],
                request.Fulfilment ?? product.Fulfilment,
                product.Aliases
            );
        }

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

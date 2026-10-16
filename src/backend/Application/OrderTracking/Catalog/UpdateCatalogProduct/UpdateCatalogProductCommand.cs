using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Catalog.UpdateCatalogProduct;

/// <summary>The shop's classification of one product: its kind, its groups, stock or drawing, and the names staff call it.</summary>
public sealed record UpdateCatalogProductCommand(
    int Id,
    int? KindId,
    IReadOnlyList<int> GroupIds,
    CatalogFulfilment? Fulfilment,
    string? Aliases
) : ICommand, ITenantScoped;

internal sealed class UpdateCatalogProductCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateCatalogProductCommand>
{
    public async Task<Result> Handle(UpdateCatalogProductCommand request, CancellationToken cancellationToken)
    {
        var product = await context
            .OrderCatalogProducts.Include(p => p.Groups)
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);
        if (product is null)
            return Result.Failure(OrderTrackingErrors.ProductNotFound);

        var groups = request.GroupIds.Distinct().ToList();
        var checkedGroups = await CatalogProducts.CheckAsync(context, request.KindId, groups, cancellationToken);
        if (checkedGroups.IsFailure)
            return checkedGroups;

        product.Classify(request.KindId, groups, request.Fulfilment, request.Aliases);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

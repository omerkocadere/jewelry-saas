using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>Catalogue products as the screens read them, and the classification rules both editors share.</summary>
internal static class CatalogProducts
{
    /// <remarks>
    /// The variants' values in the one spelling a piece stores, as the check reads them (<see cref="CatalogVariant.Spelt"/>):
    /// a row stored before the catalogue spelt them so — kept until ikas is next read — reaches the form as the rest do.
    /// </remarks>
    public static CatalogProductDto ToDto(OrderCatalogProduct product, string? merchantId) =>
        new(
            product.Id,
            product.Name,
            IkasImages.Url(merchantId, product.ImageId, IkasImages.Thumbnail),
            IkasImages.Url(merchantId, product.ImageId, IkasImages.Full),
            product.Price,
            product.PersonalizationPrompt,
            product.IsActive,
            product.KindId,
            [.. product.Groups.Select(g => g.GroupId).Order()],
            product.Fulfilment,
            [.. product.Variants.Select(v => v.Spelt())]
        );

    /// <summary>
    /// The groups a product of this kind may sit in: groups of that kind only, and none without a kind. A group belongs to
    /// one kind ("Tasma" is a Kolye group), so a ring in a necklace group would turn up under the wrong filter.
    /// </summary>
    public static async Task<Result> CheckAsync(
        IApplicationDbContext context,
        int? kindId,
        IReadOnlyCollection<int> groupIds,
        CancellationToken cancellationToken
    )
    {
        if (kindId is { } kind && !await context.OrderProductKinds.AnyAsync(k => k.Id == kind, cancellationToken))
            return Result.Failure(OrderTrackingErrors.KindNotFound);
        if (groupIds.Count == 0)
            return Result.Success();

        var found = await context
            .OrderProductGroups.Where(g => groupIds.Contains(g.Id) && g.KindId == kindId)
            .CountAsync(cancellationToken);
        return found == groupIds.Distinct().Count()
            ? Result.Success()
            : Result.Failure(OrderTrackingErrors.GroupNotFound);
    }
}

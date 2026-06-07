using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GenerateProductLabelsPdf;

public sealed record GenerateProductLabelsPdfCommand(
    int[] ProductIds,
    LabelType LabelType = LabelType.Flag,
    LabelSheetSize? SheetSize = null
) : ICommand<byte[]>, ITenantScoped;

internal sealed class GenerateProductLabelsPdfCommandHandler(
    IApplicationDbContext context,
    IShortCodeService shortCodeService,
    ILabelGenerationService labelService,
    ICurrentUser currentUser
) : ICommandHandler<GenerateProductLabelsPdfCommand, byte[]>
{
    public async Task<Result<byte[]>> Handle(
        GenerateProductLabelsPdfCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        // Tenant filtering is applied via EF Core global query filter; explicit filter is defense-in-depth.
        // AsNoTracking: products are consumed read-only for label rendering — no change tracking needed.
        var products = await context
            .Products.AsNoTracking()
            .Include(p => p.Store)
            .Where(p => p.TenantId == tenantId && request.ProductIds.Contains(p.Id))
            .ToArrayAsync(cancellationToken);

        // Report the first missing ID so the caller knows exactly what went wrong.
        var productIdSet = products.Select(p => p.Id).ToHashSet();
        // FirstOrDefault returns 0 (int default) when all IDs are found — EF auto-increment IDs are always > 0.
        var missingId = request.ProductIds.FirstOrDefault(id => !productIdSet.Contains(id));
        if (missingId != default)
        {
            return Result.Failure<byte[]>(ProductErrors.NotFound(missingId));
        }

        // StockOfficer may only generate labels for products belonging to their assigned store.
        if (currentUser.IsStockOfficer && products.Any(p => p.StoreId != currentUser.StoreId!.Value))
            return Result.Failure<byte[]>(ProductErrors.StoreForbidden);

        // Preserve caller ordering — ToArrayAsync returns DB order, not request order.
        var productsById = products.ToDictionary(p => p.Id);
        products = [.. request.ProductIds.Select(id => productsById[id])];

        var shortCodes = products.Select(p => shortCodeService.Encode(p.TenantId, p.Id)).ToArray();

        var result = await labelService.GenerateLabelsAsync(
            products,
            shortCodes,
            request.LabelType,
            request.SheetSize,
            cancellationToken
        );

        if (result.IsSuccess)
        {
            var tenantTag = new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, currentUser.TenantId);
            KuyumSmartTelemetry.Metrics.PdfLabelsGenerated.Add(products.Length, tenantTag);
        }

        return result;
    }
}

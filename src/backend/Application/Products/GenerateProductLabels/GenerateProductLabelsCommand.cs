using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GenerateProductLabels;

public sealed record GenerateProductLabelsCommand(
    int[] ProductIds,
    bool IncludePrice = false,
    LabelType LabelType = LabelType.Bone,
    LabelSheetSize SheetSize = LabelSheetSize.None
) : ICommand<byte[]>, ITenantScoped;

internal sealed class GenerateProductLabelsCommandHandler(
    IApplicationDbContext context,
    IShortCodeService shortCodeService,
    ILabelGenerationService labelService
) : ICommandHandler<GenerateProductLabelsCommand, byte[]>
{
    public async Task<Result<byte[]>> Handle(GenerateProductLabelsCommand request, CancellationToken cancellationToken)
    {
        // Tenant filtering is applied automatically via EF Core global query filter.
        // AsNoTracking: products are consumed read-only for label rendering — no change tracking needed.
        var products = await context
            .Products.AsNoTracking()
            .Where(p => request.ProductIds.Contains(p.Id))
            .ToArrayAsync(cancellationToken);

        // Report the first missing ID so the caller knows exactly what went wrong.
        var productIdSet = products.Select(p => p.Id).ToHashSet();
        var missingId = request.ProductIds.FirstOrDefault(id => !productIdSet.Contains(id));
        if (missingId != default)
        {
            return Result.Failure<byte[]>(ProductErrors.NotFound(missingId));
        }

        var shortCodes = products.Select(p => shortCodeService.Encode(p.TenantId, p.Id)).ToArray();

        return await labelService.GenerateLabelsAsync(
            products,
            shortCodes,
            request.IncludePrice,
            request.LabelType,
            request.SheetSize,
            cancellationToken
        );
    }
}

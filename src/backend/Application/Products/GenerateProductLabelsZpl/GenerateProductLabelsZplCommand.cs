using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GenerateProductLabelsZpl;

/// <summary>
/// Produces a raw ZPL payload for the supplied products, ready to be streamed
/// to a Zebra printer via Browser Print. Uses the tenant's
/// <c>LabelZplTemplate</c> when set, otherwise falls back to the embedded
/// default template (ZD621R RFID layout).
/// </summary>
public sealed record GenerateProductLabelsZplCommand(int[] ProductIds, int PrintCount = 1)
    : ICommand<string>,
        ITenantScoped;

internal sealed class GenerateProductLabelsZplCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IZplLabelRenderer zplRenderer
) : ICommandHandler<GenerateProductLabelsZplCommand, string>
{
    public async Task<Result<string>> Handle(
        GenerateProductLabelsZplCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        // Tenant is needed for the BRAND field on the label (tenant name).
        // ShortCode is stored on the product entity — no service call required.
        var products = await context
            .Products.AsNoTracking()
            .Include(p => p.Tenant)
            .Where(p => p.TenantId == tenantId && request.ProductIds.Contains(p.Id))
            .ToArrayAsync(cancellationToken);

        var productIdSet = products.Select(p => p.Id).ToHashSet();
        // FirstOrDefault returns 0 (int default) when all IDs are found — EF auto-increment IDs are always > 0.
        var missingId = request.ProductIds.FirstOrDefault(id => !productIdSet.Contains(id));
        if (missingId != default)
        {
            return Result.Failure<string>(ProductErrors.NotFound(missingId));
        }

        // Preserve caller ordering — ToArrayAsync returns DB order.
        products = [.. request.ProductIds.Select(id => products.First(p => p.Id == id))];

        // Guard: ShortCode is null during the two-phase insert window or in interrupted-transaction edge cases.
        var missingShortCode = products.FirstOrDefault(p => string.IsNullOrEmpty(p.ShortCode));
        if (missingShortCode is not null)
            return Result.Failure<string>(ProductErrors.ShortCodeMissing(missingShortCode.Id));

        // Null when the tenant hasn't uploaded a custom template — renderer falls back to the embedded default.
        var tenantTemplate = await context
            .TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.LabelZplTemplate)
            .FirstOrDefaultAsync(cancellationToken);

        var zpl = zplRenderer.Render(products, tenantTemplate, request.PrintCount);
        return Result.Success(zpl);
    }
}

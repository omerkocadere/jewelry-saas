using KuyumSmart.Application.Common.Telemetry;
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

internal sealed partial class GenerateProductLabelsZplCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IZplLabelRenderer zplRenderer,
    ILogger<GenerateProductLabelsZplCommandHandler> logger
) : ICommandHandler<GenerateProductLabelsZplCommand, string>
{
    public async Task<Result<string>> Handle(
        GenerateProductLabelsZplCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        // Tenant is needed for the BRAND field, Category for the MEASUREMENT_LABEL dimension name.
        // ShortCode is stored on the product entity — no service call required.
        var products = await context
            .Products.AsNoTracking()
            .Include(p => p.Tenant)
            .Include(p => p.Category)
            .Where(p => request.ProductIds.Contains(p.Id))
            .ToArrayAsync(cancellationToken);

        var productIdSet = products.Select(p => p.Id).ToHashSet();
        // FirstOrDefault returns 0 (int default) when all IDs are found — EF auto-increment IDs are always > 0.
        var missingId = request.ProductIds.FirstOrDefault(id => !productIdSet.Contains(id));
        if (missingId != default)
        {
            return Result.Failure<string>(ProductErrors.NotFound(missingId));
        }

        // StockOfficer may only generate labels for products belonging to their assigned store.
        if (currentUser.IsStockOfficer && products.Any(p => p.StoreId != currentUser.StoreId!.Value))
            return Result.Failure<string>(ProductErrors.StoreForbidden);

        // Preserve caller ordering — ToArrayAsync returns DB order.
        var productsById = products.ToDictionary(p => p.Id);
        products = [.. request.ProductIds.Select(id => productsById[id])];

        // Guard: ShortCode is null during the two-phase insert window or in interrupted-transaction edge cases.
        var missingShortCode = products.FirstOrDefault(p => string.IsNullOrEmpty(p.ShortCode));
        if (missingShortCode is not null)
            return Result.Failure<string>(ProductErrors.ShortCodeMissing(missingShortCode.Id));

        // Null when the tenant hasn't uploaded a custom template — renderer falls back to the embedded default.
        var tenantTemplate = await context
            .TenantSettings.AsNoTracking()
            .Select(s => s.LabelZplTemplate)
            .FirstOrDefaultAsync(cancellationToken);

        // Guard: EPC layout reserves 5 decimal chars for tenantId (max 99 999).
        // This is a hard limit of the decimal EPC encoding — exceeded values throw ArgumentOutOfRangeException.
        const int epcMaxTenantId = 99_999; // 5 decimal digits

        if (tenantId > epcMaxTenantId)
            return Result.Failure<string>(ProductErrors.EpcTenantIdOverflow);

        var zpl = zplRenderer.Render(products, tenantTemplate, request.PrintCount);

        // Guard needed: string.Join is expensive; SkipEnabledCheck = true means the generated method won't check IsEnabled itself.
        if (logger.IsEnabled(LogLevel.Information))
        {
            var shortCodes = string.Join(", ", products.Select(p => p.ShortCode));
            LogZplLabelsGenerated(
                LogCodes.ZplGenerated,
                tenantId,
                products.Length * request.PrintCount,
                request.PrintCount,
                shortCodes
            );
        }

        var tenantTag = new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, currentUser.TenantId);
        KuyumSmartTelemetry.Metrics.ZplLabelsGenerated.Add(products.Length * request.PrintCount, tenantTag);

        return Result.Success(zpl);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "ZPL labels generated [{LogCode}] — TenantId: {TenantId}, TotalLabels: {TotalLabels}, PrintCount: {PrintCount}, ShortCodes: [{ShortCodes}]",
        SkipEnabledCheck = true
    )]
    private partial void LogZplLabelsGenerated(
        string logCode,
        int tenantId,
        int totalLabels,
        int printCount,
        string shortCodes
    );
}

using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.RegisterQrScanItem;

/// <summary>
/// Records one product scan inside an open QR session. Resolves the product via
/// <see cref="QrScanCodeType"/>: ShortCode uses Sqids round-trip validation to guard
/// against a wasted DB query; ProductCode tries plain Code then CustomBarcode fallback.
/// Participant must exist (created at session-join time) — counters are updated atomically.
/// Publishes a real-time SSE event on success.
/// </summary>
public sealed record RegisterQrScanItemCommand(
    [property: JsonIgnore] int InventoryStockId = 0,
    string Code = "",
    QrScanCodeType CodeType = default
) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.InventoryStocks];
}

internal sealed class RegisterQrScanItemCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IQrScanEventBus eventBus,
    ICloudFrontSigningService cfSigningService,
    IShortCodeService shortCodeService
) : ICommandHandler<RegisterQrScanItemCommand>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result> Handle(RegisterQrScanItemCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;

        // 1. Scan exists, QR, Open.
        var scan = await dbContext
            .InventoryStocks.Where(s => s.Id == request.InventoryStockId)
            .Select(s => new
            {
                s.Id,
                s.ScanType,
                s.Status,
            })
            .FirstOrDefaultAsync(cancellationToken);

        var validationError = scan switch
        {
            null => InventoryStockErrors.NotFound(request.InventoryStockId),
            { ScanType: not InventoryScanType.QrCode } => InventoryStockErrors.NotAQrScan,
            { Status: not InventoryStockStatus.Open } => InventoryStockErrors.ScanNotOpen,
            _ => null,
        };

        if (validationError is not null)
            return Result.Failure(validationError);

        // 2. Resolve product:
        //    CodeType == ShortCode + TryDecode passes: p.ShortCode == code
        //    CodeType == ShortCode + TryDecode fails:  p.CustomBarcode == code
        //    CodeType == ProductCode:                  p.Code == code
        var code = request.Code?.Trim() ?? string.Empty;
        Expression<Func<Product, bool>> productFilter = request.CodeType switch
        {
            QrScanCodeType.ShortCode when shortCodeService.TryDecode(code, out _, out _) => p => p.ShortCode == code,
            QrScanCodeType.ShortCode => p => p.CustomBarcode == code,
            _ => p => p.Code == code,
        };

        var product = await dbContext
            .Products.AsNoTracking()
            .Where(productFilter)
            .Select(p => new
            {
                p.Id,
                p.Code,
                ImageKey = p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null)
            return Result.Failure(InventoryStockErrors.ProductCodeNotFound);

        // 3. Verify participant.
        var participant = await dbContext.InventoryStockParticipants.FirstOrDefaultAsync(
            p => p.InventoryStockId == request.InventoryStockId && p.UserId == userId,
            cancellationToken
        );

        if (participant is null)
            return Result.Failure(InventoryStockErrors.NotAParticipant);

        var scannedAt = DateTimeOffset.UtcNow;

        // 4. Check for duplicate then insert atomically.
        //    AnyAsync is the normal-path check (clean, no exception overhead).
        //    The unique index on (InventoryStockId, ProductId) remains as a safety net
        //    for the rare concurrent-scan edge case.
        var isDuplicate = await dbContext.InventoryStockDetails.AnyAsync(
            d => d.InventoryStockId == request.InventoryStockId && d.ProductId == product.Id,
            cancellationToken
        );

        if (!isDuplicate)
        {
            dbContext.InventoryStockDetails.Add(
                new InventoryStockDetail
                {
                    InventoryStockId = request.InventoryStockId,
                    ProductId = product.Id,
                    Epc = null,
                }
            );
            participant.ScansCount += 1;
            participant.LastScanAt = scannedAt;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var imageUrl = string.IsNullOrEmpty(product.ImageKey)
            ? null
            : cfSigningService.GetSignedImageUrls(product.ImageKey!).Small;

        // 5. Push real-time SSE event so connected clients do not need to poll.
        var fullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim();
        var displayName = string.IsNullOrEmpty(fullName) ? currentUser.UserName ?? string.Empty : fullName;

        eventBus.Publish(
            request.InventoryStockId,
            new QrScanBusEvent(
                SseEventTypes.ScanItem,
                JsonSerializer.Serialize(
                    new QrScanItemDto(product.Code, imageUrl, isDuplicate, displayName, scannedAt),
                    JsonOptions
                )
            )
        );

        return Result.Success();
    }
}

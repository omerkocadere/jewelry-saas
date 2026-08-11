using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.InventoryStocks.RegisterQrScanItem;

/// <summary>
/// Records one product scan inside an open QR session. Resolves the product via
/// <see cref="QrScanCodeType"/>: ShortCode uses Sqids round-trip validation to guard
/// against a wasted DB query; ProductCode tries plain Code then CustomBarcode fallback.
/// Participant must exist (created at session-join time) — counters are updated atomically.
/// Publishes a real-time SSE event on success.
/// </summary>
/// <remarks>No <c>ICacheInvalidating</c>: scan reads are live (uncached) and pushed over SSE, so registering
/// an item has no cached read to invalidate — the SSE event updates open sessions in real time.</remarks>
public sealed record RegisterQrScanItemCommand(
    [property: JsonIgnore] int InventoryStockId = 0,
    string Code = "",
    QrScanCodeType CodeType = default
) : ICommand, ITenantScoped, IRequiresModule
{
    TenantModules IRequiresModule.RequiredModule => TenantModules.Rfid;
}

internal sealed class RegisterQrScanItemCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IQrScanEventBus eventBus,
    ICloudFrontSigningService cfSigningService,
    IShortCodeService shortCodeService
) : ICommandHandler<RegisterQrScanItemCommand>
{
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

        // 4. Resolve duplicate + scope membership in ONE round-trip. Both are EXISTS sub-queries
        //    keyed on (this scan, this product), each served by an index seek — the unique index on
        //    InventoryStockDetails(InventoryStockId, ProductId) and the snapshots PK
        //    (InventoryStockId, ProductId). Folding them into a single query keeps the hot scan path
        //    at the same round-trip count as before the scope feature.
        //    - IsDuplicate: product already scanned in this session (unique index also guards inserts).
        //    - IsInScope:   product has a Stock baseline row. The baseline was built with this scan's
        //                   scope filter (store + optional category), so a missing Stock row means the
        //                   read is out of scope (different store/category). Out-of-scope reads are
        //                   still recorded below (they surface as Surplus at finalize) but must not
        //                   advance the live progress bar, which counts only in-scope products.
        var membership = await dbContext
            .InventoryStocks.Where(s => s.Id == request.InventoryStockId)
            .Select(s => new
            {
                IsDuplicate = s.Details.Any(d => d.ProductId == product.Id),
                IsInScope = s.ProductSnapshots.Any(ps => ps.ProductId == product.Id && ps.Kind == SnapshotKind.Stock),
            })
            .FirstAsync(cancellationToken);

        var isDuplicate = membership.IsDuplicate;
        var isSurplus = !membership.IsInScope;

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
        // Same display-name rule as every query, from claims rather than a row.
        var displayName = UserNameExtensions.Format(currentUser.FirstName, currentUser.LastName, currentUser.UserName);

        eventBus.Publish(
            request.InventoryStockId,
            new QrScanBusEvent(
                SseEventTypes.ScanItem,
                JsonSerializer.Serialize(
                    new QrScanItemDto(
                        product.Code,
                        imageUrl,
                        isDuplicate,
                        isSurplus,
                        // The scanner is the caller who just authenticated — never a deleted account.
                        new UserDisplay(displayName, IsDeleted: false),
                        currentUser.UserId,
                        scannedAt
                    ),
                    JsonSerializerOptions.Web
                )
            )
        );

        return Result.Success();
    }
}

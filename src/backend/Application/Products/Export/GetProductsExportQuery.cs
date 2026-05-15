using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Export;

public sealed record GetProductsExportQuery(
    string? ProductCode,
    int? CategoryId,
    ProductState? State,
    bool? IsPublic,
    int? StoreId,
    int? TenantId,
    PricingMode? PricingMode,
    MetalType? MetalType,
    DateTimeOffset? SoldAfter,
    DateTimeOffset? SoldBefore,
    int[]? SoldByUserIds
) : IQuery<byte[]>, ITenantScoped;

internal sealed class GetProductsExportQueryHandler(
    IApplicationDbContext dbContext,
    ILocalizer localizer,
    IExportBuilder exporter
) : IQueryHandler<GetProductsExportQuery, byte[]>
{
    private const int ExportLimit = 10_000;

    public async Task<Result<byte[]>> Handle(GetProductsExportQuery request, CancellationToken cancellationToken)
    {
        var rows = await BuildQuery(request).ToListAsync(cancellationToken);

        var userIds = rows.SelectMany(r => new[] { r.CreatedById, r.LastModifiedById })
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var userNames =
            userIds.Count > 0
                ? await dbContext
                    .Users.Where(u => userIds.Contains(u.Id))
                    .Select(u => new
                    {
                        u.Id,
                        u.FirstName,
                        u.LastName,
                    })
                    .ToDictionaryAsync(u => u.Id, u => $"{u.FirstName} {u.LastName}".Trim(), cancellationToken)
                : new Dictionary<int, string>();

        return exporter.Build(rows, BuildColumns(userNames));
    }

    private IQueryable<ProductExportRow> BuildQuery(GetProductsExportQuery request) =>
        dbContext
            .Products.ExcludeTrashed()
            .WhereIf(request.ProductCode, p => p.Code.Contains(request.ProductCode!))
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.TenantId, p => p.TenantId == request.TenantId!.Value)
            .WhereIf(request.PricingMode, p => p.PricingMode == request.PricingMode!.Value)
            .WhereIf(
                request.MetalType,
                p => p.PricingMode == Domain.Products.PricingMode.GramBased && p.MetalType == request.MetalType!.Value
            )
            .WhereIf(request.SoldAfter, p => p.SoldAt >= request.SoldAfter!.Value)
            .WhereIf(request.SoldBefore, p => p.SoldAt < request.SoldBefore!.Value.AddDays(1))
            .WhereIf(
                request.SoldByUserIds?.Length > 0,
                p => p.SoldByUserId != null && request.SoldByUserIds!.Contains(p.SoldByUserId!.Value)
            )
            .OrderBy("Created desc")
            .Take(ExportLimit)
            .AsNoTracking()
            .Select(p => new ProductExportRow(
                p.Code,
                p.Category != null ? p.Category.Name : string.Empty,
                p.State.ToString(),
                p.PricingMode.ToString(),
                p.PricingMode == Domain.Products.PricingMode.GramBased ? p.MetalType.ToString() : null,
                p.Purity != Karat.None ? p.Purity.ToString() : null,
                p.GrossWeight,
                p.NetWeight,
                p.IsPublic,
                p.Store != null ? p.Store.Name : null,
                p.SoldAt,
                p.SoldPrice,
                p.SoldCurrencyCode != DisplayCurrency.None ? p.SoldCurrencyCode.ToString() : null,
                p.SoldByUserFullName,
                p.Created,
                p.CreatedBy,
                p.LastModified,
                p.LastModifiedBy
            ));

    private (string, Func<ProductExportRow, object?>)[] BuildColumns(IReadOnlyDictionary<int, string> userNames) =>
        [
            (localizer["Export.ProductCode"], r => r.Code),
            (localizer["Export.Category"], r => r.CategoryName),
            (localizer["Export.State"], r => r.State),
            (localizer["Export.PricingMode"], r => r.PricingMode),
            (localizer["Export.MetalType"], r => r.MetalType),
            (localizer["Export.Purity"], r => r.Purity),
            (localizer["Export.GrossWeight"], r => r.GrossWeight),
            (localizer["Export.NetWeight"], r => r.NetWeight),
            (localizer["Export.IsPublic"], r => r.IsPublic ? localizer["Export.Yes"] : localizer["Export.No"]),
            (localizer["Export.Store"], r => r.StoreName),
            (localizer["Export.SoldAt"], r => r.SoldAt),
            (localizer["Export.SoldPrice"], r => r.SoldPrice),
            (localizer["Export.SoldCurrency"], r => r.SoldCurrencyCode),
            (localizer["Export.SoldBy"], r => r.SoldByUserFullName),
            (localizer["Export.CreatedAt"], r => r.Created),
            (
                localizer["Export.CreatedBy"],
                r => r.CreatedById is { } createdById ? userNames.GetValueOrDefault(createdById) : null
            ),
            (localizer["Export.LastModified"], r => r.LastModified),
            (
                localizer["Export.LastModifiedBy"],
                r => r.LastModifiedById is { } lastModifiedById ? userNames.GetValueOrDefault(lastModifiedById) : null
            ),
        ];
}

internal record ProductExportRow(
    string Code,
    string CategoryName,
    string State,
    string PricingMode,
    string? MetalType,
    string? Purity,
    decimal? GrossWeight,
    decimal? NetWeight,
    bool IsPublic,
    string? StoreName,
    DateTimeOffset? SoldAt,
    decimal? SoldPrice,
    string? SoldCurrencyCode,
    string? SoldByUserFullName,
    DateTimeOffset Created,
    int? CreatedById,
    DateTimeOffset? LastModified,
    int? LastModifiedById
);

using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.DependencyInjection;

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
    int[]? SoldByUserIds,
    decimal? SoldPriceMin,
    decimal? SoldPriceMax,
    ExportFormat? Format
) : IQuery<byte[]>, ITenantScoped, IProductFilter;

internal sealed class GetProductsExportQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IExchangeRateService exchangeRateService,
    ILocalizer localizer,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder,
    [FromKeyedServices(ExportFormat.Csv)] IExportBuilder csvBuilder
) : IQueryHandler<GetProductsExportQuery, byte[]>
{
    private const int ExportLimit = 10_000;

    public async Task<Result<byte[]>> Handle(GetProductsExportQuery request, CancellationToken cancellationToken)
    {
        decimal tryRateVal = 0,
            usdRateVal = 0,
            eurRateVal = 0;

        if (request.SoldPriceMin.HasValue || request.SoldPriceMax.HasValue)
        {
            var displayCurrency = currentUser.TenantId.HasValue
                ? await dbContext
                    .TenantSettings.AsNoTracking()
                    .Where(s => s.TenantId == currentUser.TenantId.Value)
                    .Select(s => s.PreferredCurrency)
                    .SingleAsync(cancellationToken)
                : DisplayCurrency.TRY;

            var conversionRates = await exchangeRateService.GetConversionRatesAsync(displayCurrency, cancellationToken);
            var tryRate = conversionRates.GetValueOrDefault(DisplayCurrency.TRY);
            var usdRate = conversionRates.GetValueOrDefault(DisplayCurrency.USD);
            var eurRate = conversionRates.GetValueOrDefault(DisplayCurrency.EUR);

            if (!tryRate.HasValue || !usdRate.HasValue || !eurRate.HasValue)
                return Result.Failure<byte[]>(ExchangeRateErrors.ConversionRatesUnavailable);

            tryRateVal = tryRate.Value;
            usdRateVal = usdRate.Value;
            eurRateVal = eurRate.Value;
        }

        var rows = await BuildQuery(request, tryRateVal, usdRateVal, eurRateVal).ToListAsync(cancellationToken);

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
                : [];

        IExportBuilder builder = request.Format == ExportFormat.Csv ? csvBuilder : excelBuilder;
        return builder.Build(rows, BuildColumns(userNames));
    }

    private IQueryable<ProductExportRow> BuildQuery(
        GetProductsExportQuery request,
        decimal tryRateVal,
        decimal usdRateVal,
        decimal eurRateVal
    ) =>
        dbContext
            .Products.ExcludeTrashed()
            .ApplyProductFilters(request, tryRateVal, usdRateVal, eurRateVal)
            .OrderBy("Created desc")
            .Take(ExportLimit)
            .AsNoTracking()
            .Select(p => new ProductExportRow(
                p.Code,
                p.ShortCode,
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

    private (string, Func<ProductExportRow, object?>)[] BuildColumns(IReadOnlyDictionary<int, string> userNames)
    {
        var columns = new List<(string, Func<ProductExportRow, object?>)>
        {
            (localizer["Export.ProductCode"], r => r.Code),
        };

        // if (currentUser.IsSuperAdmin)
        //     columns.Add((localizer["Export.ShortCode"], r => r.ShortCode));

        columns.Add((localizer["Export.ShortCode"], r => r.ShortCode));

        columns.AddRange([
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
        ]);

        return [.. columns];
    }
}

internal record ProductExportRow(
    string Code,
    string? ShortCode,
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

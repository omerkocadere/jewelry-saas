using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.Products.Export;

public sealed record GetProductsExportQuery : IQuery<byte[]>, ITenantScoped, IOpenToSuperAdmin, IProductFilter
{
    public string? ProductCode { get; init; }
    public string? ProductName { get; init; }
    public int? CategoryId { get; init; }
    public ProductState? State { get; init; }
    public bool? IsPublic { get; init; }
    public int? StoreId { get; init; }
    public int? TenantId { get; init; }
    public PricingMode? PricingMode { get; init; }
    public MetalType? MetalType { get; init; }
    public Karat? Purity { get; init; }
    public int[]? SoldByUserIds { get; init; }
    public DateTimeOffset? SoldAfter { get; init; }
    public DateTimeOffset? SoldBefore { get; init; }
    public decimal? SoldPriceMin { get; init; }
    public decimal? SoldPriceMax { get; init; }
    public decimal? MeasurementValue { get; init; }
    public ExportFormat? Format { get; init; }
    public DateTimeOffset? CreatedAfter { get; init; }
    public DateTimeOffset? CreatedBefore { get; init; }
    public int[]? CreatedByUserIds { get; init; }
    public DateTimeOffset? LastModifiedAfter { get; init; }
    public DateTimeOffset? LastModifiedBefore { get; init; }
    public int[]? LastModifiedByUserIds { get; init; }
}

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
            var displayCurrency = await dbContext.GetPreferredCurrencyAsync(currentUser, cancellationToken);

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

        var userNames = await dbContext.Users.ResolveAsync(
            rows.SelectMany(r => new[] { r.CreatedBy, r.LastModifiedBy, r.SoldByUserId }),
            cancellationToken
        );
        // Fills the seller flag too — ProductExportRow declares ISellerUserName. The name itself
        // stays the sale-time snapshot.
        userNames.Enrich(rows);

        IExportBuilder builder = request.Format == ExportFormat.Csv ? csvBuilder : excelBuilder;
        return builder.Build(rows, BuildColumns());
    }

    /// <remarks>
    /// The shop's own pieces through the tenant filter; every shop's for the platform, narrowed to one by
    /// <see cref="GetProductsExportQuery.TenantId"/> when it names one. A shop that names another reads nothing: the
    /// filter and the name are ANDed.
    /// </remarks>
    private IQueryable<ProductExportRow> BuildQuery(
        GetProductsExportQuery request,
        decimal tryRateVal,
        decimal usdRateVal,
        decimal eurRateVal
    ) =>
        (dbContext.DataScope.IsPlatform ? dbContext.Products.AcrossShops() : dbContext.Products)
            .ExcludeTrashed()
            .ApplyProductFilters(request, tryRateVal, usdRateVal, eurRateVal)
            .OrderByDescending(p => p.Created)
            .ThenByDescending(p => p.Id)
            .Take(ExportLimit)
            .AsNoTracking()
            .ProjectToType<ProductExportRow>();

    private (string, Func<ProductExportRow, object?>)[] BuildColumns()
    {
        // A spreadsheet cell carries neither the trash icon nor the tooltip the tables use, so the
        // marker degrades to a suffix. Empty names stay empty — a bare "(deleted)" names nobody.
        string? MarkDeleted(string? name, bool isDeleted) =>
            string.IsNullOrEmpty(name) || !isDeleted ? name : name + localizer["Export.DeletedUserSuffix"];

        var columns = new List<(string, Func<ProductExportRow, object?>)>
        {
            (localizer["Export.ProductCode"], r => r.Code),
            (localizer["Export.ProductName"], r => r.ProductName),
        };

        if (currentUser.IsSuperAdmin)
            columns.Add((localizer["Export.ShortCode"], r => r.ShortCode));

        columns.AddRange([
            (localizer["Export.Description"], r => r.Description),
            (localizer["Export.Category"], r => r.CategoryName),
            (localizer["Export.State"], r => r.State),
            (localizer["Export.PricingMode"], r => r.PricingMode),
            (localizer["Export.MetalType"], r => r.MetalType),
            (localizer["Export.Purity"], r => r.Purity),
            (localizer["Export.GrossWeight"], r => r.GrossWeight),
            (localizer["Export.NetWeight"], r => r.NetWeight),
            (localizer["Export.MeasurementValue"], r => r.MeasurementValue),
            (localizer["Export.IsPublic"], r => r.IsPublic ? localizer["Export.Yes"] : localizer["Export.No"]),
            (localizer["Export.Store"], r => r.StoreName),
            (localizer["Export.SoldAt"], r => r.SoldAt),
            (localizer["Export.SoldPrice"], r => r.SoldPrice),
            (localizer["Export.SoldCurrency"], r => r.SoldCurrencyCode),
            (localizer["Export.SoldBy"], r => MarkDeleted(r.SoldByUserFullName, r.SoldByUserIsDeleted)),
            (localizer["Export.CreatedAt"], r => r.Created),
            (localizer["Export.CreatedBy"], r => MarkDeleted(r.CreatedByFullName, r.CreatedByIsDeleted)),
            (localizer["Export.LastModified"], r => r.LastModified),
            (localizer["Export.LastModifiedBy"], r => MarkDeleted(r.LastModifiedByFullName, r.LastModifiedByIsDeleted)),
        ]);

        return [.. columns];
    }
}

internal sealed class ProductExportRow : IAuditUserNames, ISellerUserName
{
    public string Code { get; init; } = string.Empty;
    public string? ShortCode { get; init; }
    public string? ProductName { get; init; }
    public string? Description { get; init; }
    public string? CategoryName { get; init; }
    public string State { get; init; } = string.Empty;
    public string PricingMode { get; init; } = string.Empty;
    public string? MetalType { get; init; }
    public string? Purity { get; init; }
    public decimal? GrossWeight { get; init; }
    public decimal? NetWeight { get; init; }
    public decimal? MeasurementValue { get; init; }
    public bool IsPublic { get; init; }
    public string? StoreName { get; init; }
    public DateTimeOffset? SoldAt { get; init; }
    public decimal? SoldPrice { get; init; }
    public string? SoldCurrencyCode { get; init; }
    public int? SoldByUserId { get; init; }
    public string? SoldByUserFullName { get; init; }
    public bool SoldByUserIsDeleted { get; set; }
    public DateTimeOffset Created { get; init; }
    public int? CreatedBy { get; init; }
    public string? CreatedByFullName { get; set; }
    public bool CreatedByIsDeleted { get; set; }
    public DateTimeOffset? LastModified { get; init; }
    public int? LastModifiedBy { get; init; }
    public string? LastModifiedByFullName { get; set; }
    public bool LastModifiedByIsDeleted { get; set; }
}

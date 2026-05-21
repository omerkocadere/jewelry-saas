using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Common fields shared by <see cref="CreateProduct.CreateProductCommand"/> and
/// <see cref="UpdateProduct.UpdateProductCommand"/>.
/// Used as a generic constraint on <see cref="ProductCommandValidatorBase{TCommand}"/> to
/// eliminate validation duplication between Create and Update.
/// </summary>
public interface IProductFormCommand
{
    PricingMode PricingMode { get; }
    MetalType? MetalType { get; }
    Karat? Purity { get; }
    decimal? GrossWeight { get; }
    decimal? NetWeight { get; }
    decimal? Workmanship { get; }
    decimal? FixedCost { get; }
    DisplayCurrency? FixedCostCurrency { get; }
    decimal ProfitMargin { get; }
    string? ProductName { get; }
    string? Description { get; }
    int CategoryId { get; }
    int StoreId { get; }
    ProductState State { get; }
    decimal? SoldPrice { get; }
    DisplayCurrency? SoldCurrencyCode { get; }
    bool IsPublic { get; }
    string? CustomBarcode { get; }
    decimal? MeasurementValue { get; }
}

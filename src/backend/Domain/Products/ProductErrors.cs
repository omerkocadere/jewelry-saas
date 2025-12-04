namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "Product.GetByShortCode.NotFound",
        "No product found for the specified short code."
    );

    public static readonly Error MultipleFound = Error.Problem(
        "Product.GetByShortCode.MultipleFound",
        "Multiple products were found for the specified short code. Short code must be unique."
    );
}

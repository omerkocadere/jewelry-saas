namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

// The shapes of IkasShopDocuments' answers. Everything that can be absent is nullable: a field ikas leaves out must not
// fail a whole page. Timestamps are epoch milliseconds, money a JSON float.

internal sealed record MerchantData(WireMerchant? GetMerchant);

internal sealed record WireMerchant(string? Id);

internal sealed record ListProductData(WireProductPage? ListProduct);

internal sealed record WireProductPage(int Count, bool? HasNext, IReadOnlyList<WireProduct>? Data);

internal sealed record WireProduct(
    string Id,
    string? Name,
    bool? Deleted,
    string? ProductOptionSetId,
    IReadOnlyList<WireProductVariant>? Variants
);

internal sealed record WireProductVariant(
    bool? IsActive,
    bool? Deleted,
    IReadOnlyList<WireVariantValue>? VariantValues,
    IReadOnlyList<WireProductImage>? Images,
    IReadOnlyList<WireProductPrice>? Prices
);

internal sealed record WireVariantValue(string? VariantTypeName, string? VariantValueName);

internal sealed record WireProductImage(string? ImageId, bool? IsMain, double? Order);

internal sealed record WireProductPrice(decimal? SellPrice, decimal? DiscountPrice);

internal sealed record ListOptionSetData(IReadOnlyList<WireOptionSet>? ListProductOptionSet);

internal sealed record WireOptionSet(string Id, IReadOnlyList<WireOptionSetOption>? Options);

internal sealed record WireOptionSetOption(string? Name, string? Type, double? Order);

internal sealed record ListTrackedOrderData(WireTrackedOrderPage? ListOrder);

internal sealed record WireTrackedOrderPage(int Count, IReadOnlyList<WireTrackedOrder>? Data);

internal sealed record WireTrackedOrder(
    string Id,
    string? OrderNumber,
    double? OrderedAt,
    string? Status,
    string? OrderPackageStatus,
    double? CancelledAt,
    double? DeliveredAt,
    double? CustomerOrderCount,
    string? Note,
    string? GiftPackageNote,
    decimal? TotalFinalPrice,
    WireCustomer? Customer,
    WireTrackedAddress? ShippingAddress,
    IReadOnlyList<WirePaymentType>? PaymentMethods,
    IReadOnlyList<WireShippingFee>? ShippingLines,
    IReadOnlyList<WirePackage>? OrderPackages,
    IReadOnlyList<WireTrackedLine>? OrderLineItems
);

internal sealed record WireTrackedAddress(
    string? FirstName,
    string? LastName,
    string? Phone,
    string? AddressLine1,
    string? AddressLine2,
    WireNamed? City,
    WireNamed? District
);

internal sealed record WirePaymentType(string? Type);

internal sealed record WireShippingFee(decimal? FinalPrice);

internal sealed record WirePackage(double? CreatedAt, WireTrackingInfo? TrackingInfo);

internal sealed record WireTrackingInfo(string? CargoCompany, string? TrackingNumber, string? TrackingLink);

internal sealed record WireTrackedLine(
    string Id,
    decimal? Quantity,
    decimal? FinalUnitPrice,
    decimal? DiscountPrice,
    decimal? Price,
    string? Status,
    WireTrackedVariant? Variant,
    IReadOnlyList<WireLineOption>? Options
);

internal sealed record WireTrackedVariant(
    string? Name,
    string? ProductId,
    string? MainImageId,
    IReadOnlyList<WireVariantValue>? VariantValues
);

internal sealed record WireLineOption(string? Name, string? Type, IReadOnlyList<WireLineOptionValue>? Values);

internal sealed record WireLineOptionValue(string? Value);

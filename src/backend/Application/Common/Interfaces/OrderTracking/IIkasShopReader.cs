using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>A variant type and the value a product variant or an order line has in it: "Zincir Uzunluğu" = "50 cm".</summary>
public sealed record IkasVariantValue(string TypeName, string ValueName);

/// <summary>A variant type a product is sold in, and its values: "Zincir Uzunluğu" — 40, 50, 60, 70 cm.</summary>
public sealed record IkasVariantType(string TypeName, IReadOnlyList<string> Values);

/// <summary>A text the customer wrote on an order line, under the store's prompt: "Harflerinizi yazınız" = "N K C".</summary>
public sealed record IkasTextOption(string Name, string Value);

/// <summary>A product of the shop's ikas store, with every value each of its variant types is sold in.</summary>
/// <param name="Price">The first active variant's selling price — a starting point for an order typed in the panel.</param>
/// <param name="PersonalizationPrompt">What the store asks the customer to write ("Harflerinizi yazınız"), if anything.</param>
public sealed record IkasCatalogProduct(
    string Id,
    string Name,
    string? MainImageId,
    decimal? Price,
    bool IsActive,
    IReadOnlyList<IkasVariantType> Variants,
    string? PersonalizationPrompt
);

/// <summary>One line of an ikas order, as the store has it.</summary>
/// <param name="Status">The line's own status — a line can be cancelled inside an order that goes on.</param>
public sealed record IkasTrackedLine(
    string Id,
    string? Status,
    string? ProductId,
    string Name,
    string? MainImageId,
    int Quantity,
    decimal UnitPrice,
    IReadOnlyList<IkasVariantValue> VariantValues,
    IReadOnlyList<IkasTextOption> TextOptions
);

/// <summary>An ikas order, everything the tracking panel reads from it.</summary>
public sealed record IkasTrackedOrder(
    string Id,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    string? Status,
    string? PackageStatus,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? DeliveredAt,
    int CustomerOrderCount,
    string RecipientName,
    string Phone,
    string City,
    string District,
    string AddressLine,
    string? PaymentType,
    decimal ShippingFee,
    decimal Total,
    string? GiftNote,
    string? CustomerNote,
    string? Carrier,
    string? TrackingNumber,
    string? TrackingLink,
    DateTimeOffset? ShippedAt,
    IReadOnlyList<IkasTrackedLine> Lines
);

/// <summary>
/// What the order-tracking panel reads from a shop's ikas store: its products and its orders. Reads only — the panel
/// never writes to ikas. Shares the connection, token, call budget and retry rule of <see cref="Marketplace.IIkasClient"/>.
/// </summary>
public interface IIkasShopReader
{
    /// <summary>The store's merchant id — part of every product picture's address.</summary>
    Task<Result<string>> GetMerchantIdAsync(IkasCredentials credentials, CancellationToken cancellationToken);

    /// <summary>Every product of the store, all pages, with the personalization prompt of its option set.</summary>
    Task<Result<IReadOnlyList<IkasCatalogProduct>>> ListProductsAsync(
        IkasCredentials credentials,
        CancellationToken cancellationToken
    );

    /// <summary>Every order changed in ikas at or after <paramref name="since"/>, all pages of it.</summary>
    Task<Result<IReadOnlyList<IkasTrackedOrder>>> ListOrdersChangedSinceAsync(
        IkasCredentials credentials,
        DateTimeOffset since,
        CancellationToken cancellationToken
    );
}

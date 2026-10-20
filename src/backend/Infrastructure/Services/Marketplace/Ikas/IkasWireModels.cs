using System.Text.Json.Serialization;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

// The shapes ikas sends, read with the web JSON defaults (camelCase, case-insensitive). Everything that can be
// absent is nullable: a field ikas leaves out must not fail a whole page. Timestamps are epoch milliseconds,
// money is a JSON float read straight into decimal.

// ikas's expires_in is not read: the token is cached for IkasOptions.TokenLifetime, set below what ikas grants.
internal sealed record IkasTokenResponse([property: JsonPropertyName("access_token")] string? AccessToken);

internal sealed record GraphQlEnvelope<TData>(TData? Data, IReadOnlyList<GraphQlError>? Errors)
    where TData : class;

internal sealed record GraphQlError(string? Message, GraphQlErrorExtensions? Extensions);

internal sealed record GraphQlErrorExtensions(string? Code);

internal sealed record ListOrderData(WireOrderPage? ListOrder);

internal sealed record DownloadInvoiceData(string? DownloadOrderInvoice);

internal sealed record AuthorizedAppData(WireAuthorizedApp? GetAuthorizedApp);

internal sealed record WireAuthorizedApp(string? Id);

internal sealed record AddOrderInvoiceData(WireOrderId? AddOrderInvoice);

internal sealed record WireOrderId(string? Id);

internal sealed record WireOrderPage(int Count, IReadOnlyList<WireOrder>? Data);

/// <summary>One aliased <c>listOrder</c> of <see cref="IkasGraphQlDocuments.CountOrders"/> — its count and nothing else.</summary>
internal sealed record WireOrderCount(int Count);

internal sealed record WireOrder(
    string Id,
    string? OrderNumber,
    double? OrderedAt,
    double? CancelledAt,
    string? Status,
    string? OrderPaymentStatus,
    string? OrderPackageStatus,
    decimal? TotalPrice,
    decimal? TotalFinalPrice,
    string? CurrencyCode,
    string? Note,
    WireNamed? SalesChannel,
    WireCustomer? Customer,
    WireAddress? BillingAddress,
    WireAddress? ShippingAddress,
    IReadOnlyList<WireLine>? OrderLineItems,
    IReadOnlyList<WireShippingLine>? ShippingLines,
    IReadOnlyList<WireAdjustment>? OrderAdjustments,
    IReadOnlyList<WireTaxLine>? TaxLines,
    IReadOnlyList<WirePayment>? PaymentMethods,
    IReadOnlyList<WireInvoice>? Invoices,
    double? UpdatedAt = null,
    double? PaidAt = null
);

internal sealed record WireNamed(string? Name);

internal sealed record WireCustomer(string? FullName, string? Email, string? Phone);

internal sealed record WireAddress(
    string? FirstName,
    string? LastName,
    string? Company,
    string? TaxNumber,
    string? TaxOffice,
    string? IdentityNumber,
    string? Phone,
    string? AddressLine1,
    string? AddressLine2,
    string? PostalCode,
    WireNamed? District,
    WireNamed? City,
    WireNamed? State,
    WireNamed? Country
);

internal sealed record WireLine(
    string? Id,
    decimal? Quantity,
    decimal? Price,
    decimal? DiscountPrice,
    WireVariant? Variant,
    string? Status = null
);

internal sealed record WireVariant(string? Name, string? Sku);

internal sealed record WireShippingLine(string? Title, decimal? FinalPrice);

internal sealed record WireAdjustment(string? Name, decimal? Amount, string? Type);

internal sealed record WireTaxLine(decimal? Price, decimal? Rate);

internal sealed record WirePayment(string? Type, string? PaymentGatewayName, decimal? Price);

internal sealed record WireInvoice(
    string Id,
    string? InvoiceNumber,
    string? Type,
    double? CreatedAt,
    bool? HasPdf,
    string? AppName
);

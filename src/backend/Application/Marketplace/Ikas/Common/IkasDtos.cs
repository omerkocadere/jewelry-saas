using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>Whether the shop has an ikas store connected. Never carries the secret.</summary>
/// <param name="IsConnected">A connection row exists for the shop.</param>
/// <param name="ClientIdHint">Enough of the client ID to tell which ikas app is connected — not the whole of it.</param>
/// <param name="VerifiedAt">When ikas last accepted these credentials.</param>
/// <param name="RequiresReconnect">
/// The saved secret will not open on this server (restored from another environment, or the key rotated).
/// The store is connected on paper; it has to be connected again before it can be queried.
/// </param>
public sealed record IkasConnectionDto(
    bool IsConnected,
    string? ClientIdHint,
    DateTimeOffset? VerifiedAt,
    bool RequiresReconnect
)
{
    public static readonly IkasConnectionDto None = new(false, null, null, false);

    public static IkasConnectionDto Connected(MarketplaceConnection connection, bool requiresReconnect) =>
        new(true, Hint(connection.ClientId), connection.VerifiedAt, requiresReconnect);

    /// <summary>Enough of the id to recognise the app ("5ce015a2…"), not the whole of it.</summary>
    private static string Hint(string clientId) => clientId.Length <= 8 ? clientId : $"{clientId[..8]}…";
}

/// <summary>
/// An order with money taken that changed, as the automatic invoicing run reads it: enough to tell whether it is new,
/// open and not invoiced in ikas — its lines' states included, since a line cancel shows nowhere else — and nobody's
/// name. The run reads the buyer only from the one order it invoices.
/// </summary>
/// <param name="Status">ikas <c>OrderStatusEnum</c>.</param>
/// <param name="PaymentStatus">ikas <c>OrderPaymentStatusEnum</c>.</param>
/// <param name="PackageStatus">ikas <c>OrderPackageStatusEnum</c>.</param>
/// <param name="CancelledAt">When ikas recorded the order as cancelled, if it did.</param>
/// <param name="InvoiceCount">Invoices recorded on the order in ikas.</param>
public sealed record IkasOrderChange(
    string Id,
    DateTimeOffset OrderedAt,
    string Status,
    string? PaymentStatus,
    string? PackageStatus,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<IkasLineState> Lines,
    int InvoiceCount
);

/// <summary>
/// An order as the closure rules read it: only what says whether the channel cancelled or refunded it — its own
/// status, where its parcel is, and each line's state. Not the payment: ikas leaves a refunded order <c>OVER_PAID</c>.
/// </summary>
/// <param name="Status">ikas <c>OrderStatusEnum</c>.</param>
/// <param name="PackageStatus">ikas <c>OrderPackageStatusEnum</c>.</param>
/// <param name="CancelledAt">When ikas recorded the order as cancelled, if it did.</param>
public sealed record IkasOrderClosureSnapshot(
    string Id,
    string Status,
    string? PackageStatus,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<IkasLineState> Lines
);

/// <summary>One line of an <see cref="IkasOrderClosureSnapshot"/>.</summary>
/// <param name="Status">ikas <c>OrderLineItemStatusEnum</c> — <c>CANCELLED</c> and <c>REFUNDED</c> close a line.</param>
public sealed record IkasLineState(string Status, decimal Quantity);

/// <summary>One order on the list: what a person scanning a phone needs to pick it out.</summary>
/// <remarks>
/// Statuses are ikas's own enum names as strings, so a value ikas adds tomorrow still arrives — the screen
/// shows it raw rather than the list failing to load.
/// </remarks>
/// <param name="Id">ikas's order id.</param>
/// <param name="OrderNumber">The number the customer and the shop see.</param>
/// <param name="OrderedAt">When the customer placed it.</param>
/// <param name="Status">ikas <c>OrderStatusEnum</c>.</param>
/// <param name="PaymentStatus">ikas <c>OrderPaymentStatusEnum</c>.</param>
/// <param name="PackageStatus">ikas <c>OrderPackageStatusEnum</c> — where the parcel is.</param>
/// <param name="TotalFinalPrice">What the customer pays.</param>
/// <param name="CurrencyCode">ISO code of the order's currency.</param>
/// <param name="CustomerName">The billing name, the company's when the order is billed to one.</param>
/// <param name="IsCorporate">Billed to a company with a tax number — an e-Fatura candidate rather than e-Arşiv.</param>
/// <param name="InvoiceCount">Invoices recorded on the order in ikas. Zero does not prove no invoice was issued elsewhere.</param>
/// <param name="CustomerPhone">The customer's phone, else the billing one. ikas's search matches it, so the list shows it when a search was answered by it.</param>
/// <param name="CustomerEmail">The customer's e-mail — matched by ikas's search as well.</param>
public sealed record IkasOrderListItemDto(
    string Id,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    string Status,
    string? PaymentStatus,
    string? PackageStatus,
    decimal TotalFinalPrice,
    string CurrencyCode,
    string? CustomerName,
    bool IsCorporate,
    int InvoiceCount,
    string? CustomerPhone,
    string? CustomerEmail
)
{
    /// <summary>
    /// On a search's rows: the field that holds a typed word the row's number and name do not — the phone or the
    /// e-mail, which the row then shows. Null when the row shows what it matched, and without a search.
    /// </summary>
    public IkasSearchMatch? MatchedOn { get; init; }

    /// <summary>The order's invoice from KuyumSmart, in the shop's current mode. Null when it has none.</summary>
    public InvoiceStateDto? Invoice { get; init; }
}

/// <summary>Where a search found an order that its number and name do not show.</summary>
public enum IkasSearchMatch
{
    Phone,
    Email,
}

/// <summary>One order in full: the parties, the lines, the money and the invoices.</summary>
/// <param name="TotalPrice">The lines at their sale prices, before order-level discounts and shipping.</param>
/// <param name="TotalFinalPrice">What the customer pays: after order-level discounts, with shipping.</param>
public sealed record IkasOrderDetailDto(
    string Id,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    DateTimeOffset? CancelledAt,
    string Status,
    string? PaymentStatus,
    string? PackageStatus,
    decimal TotalPrice,
    decimal TotalFinalPrice,
    string CurrencyCode,
    string? SalesChannel,
    string? Note,
    IkasCustomerDto? Customer,
    IkasAddressDto? BillingAddress,
    IkasAddressDto? ShippingAddress,
    IReadOnlyList<IkasOrderLineDto> Lines,
    IReadOnlyList<IkasChargeDto> ShippingLines,
    IReadOnlyList<IkasChargeDto> Adjustments,
    IReadOnlyList<IkasTaxLineDto> TaxLines,
    IReadOnlyList<IkasPaymentDto> Payments,
    IReadOnlyList<IkasInvoiceDto> Invoices
)
{
    /// <summary>The order's invoice from KuyumSmart, in the shop's current mode. Null when it has none.</summary>
    public InvoiceStateDto? Invoice { get; init; }
}

/// <summary>The account that placed the order. Absent for some point-of-sale orders.</summary>
public sealed record IkasCustomerDto(string? FullName, string? Email, string? Phone);

/// <summary>An order's billing or shipping address, as the customer typed it at checkout.</summary>
/// <param name="TaxNumber">VKN — present when billed to a company.</param>
/// <param name="IdentityNumber">TCKN — an individual's, when they gave one.</param>
public sealed record IkasAddressDto(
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
    string? District,
    string? City,
    string? State,
    string? Country
);

/// <summary>One product line.</summary>
/// <remarks>
/// Not ikas's <c>finalPrice</c>: it carries the line's share of the order's discounts and interest, so a screen drawing
/// it and then the adjustments would count them twice. The lines at their sale prices add up to the subtotal.
/// </remarks>
/// <param name="ListPrice">The catalogue price, before any campaign.</param>
/// <param name="SalePrice">The price it sold at, after product-level discounts.</param>
public sealed record IkasOrderLineDto(string Id, string Name, string? Sku, decimal Quantity, decimal ListPrice, decimal? SalePrice);

/// <summary>A shipping line or an order-level adjustment: a named amount.</summary>
/// <param name="IsDiscount">An adjustment that lowers the total (ikas's DECREMENT).</param>
public sealed record IkasChargeDto(string Name, decimal Amount, bool IsDiscount);

/// <summary>
/// VAT at one rate, as ikas includes it in the total — its flat rate on the whole price, which is never a jeweler's VAT
/// on gold: the invoice's, with VAT on the workmanship only, is the one that counts.
/// </summary>
public sealed record IkasTaxLineDto(decimal Rate, decimal Amount);

/// <summary>How the order was paid.</summary>
public sealed record IkasPaymentDto(string Type, string? GatewayName, decimal? Amount);

/// <summary>An invoice recorded on the order in ikas — by an invoicing app, or written back by us.</summary>
public sealed record IkasInvoiceDto(
    string Id,
    string InvoiceNumber,
    string Type,
    DateTimeOffset? CreatedAt,
    bool HasPdf,
    string? AppName
);

/// <summary>A page of the shop's ikas orders.</summary>
public sealed class IkasOrderList(
    IReadOnlyCollection<IkasOrderListItemDto> items,
    int totalCount,
    int pageNumber,
    int pageSize,
    int? searchScanLimit
) : PaginatedList<IkasOrderListItemDto>(items, totalCount, pageNumber, pageSize)
{
    /// <summary>
    /// Set when a search matched more orders than are read: the list holds what matched among the newest this many, and
    /// the screen says so. Null when every match was read, and always without a search.
    /// </summary>
    public int? SearchScanLimit { get; } = searchScanLimit;
}

/// <summary>How many of the shop's ikas orders each period holds — each the list that period opens.</summary>
/// <param name="Periods">One per period, in the order the periods were asked.</param>
public sealed record IkasOrderCountsDto(IReadOnlyList<IkasPeriodCountDto> Periods);

/// <summary>How many orders one period's list holds.</summary>
/// <param name="Count">The orders the list for this period holds — never more than a search reads.</param>
/// <param name="AtLeast">
/// True when a search matched more orders in this period than are read: the period holds at least
/// <paramref name="Count"/>, and the picker says "61+". False when the count is exact.
/// </param>
public sealed record IkasPeriodCountDto(int Count, bool AtLeast);

/// <summary>An invoice's PDF, ready to hand to the browser.</summary>
public sealed record IkasInvoiceFile(byte[] Content, string FileName);

/// <summary>An order as it is invoiced — what an invoice is figured from and addressed to.</summary>
/// <remarks>
/// Not a screen's DTO. The invoice is figured on <see cref="TotalFinalPrice"/> alone; its lines only name the products,
/// and say whether ikas cancelled or refunded any of them.
/// </remarks>
/// <param name="PaidAt">
/// When ikas saw the payment complete — set for one taken after the order (a transfer, a payment on delivery), empty for a
/// card paid at checkout (Sun Jewel, 2026-10-20: 21 paid card orders without it, every paid transfer with it).
/// </param>
/// <param name="InvoiceCount">Invoices recorded on the order in ikas — an invoice cut elsewhere, when we did not write it.</param>
public sealed record IkasInvoiceSource(
    string Id,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? CancelledAt,
    string Status,
    string? PaymentStatus,
    string? PackageStatus,
    decimal TotalFinalPrice,
    string CurrencyCode,
    IkasCustomerDto? Customer,
    IkasAddressDto? BillingAddress,
    IkasAddressDto? ShippingAddress,
    IReadOnlyList<IkasInvoiceSourceLine> Lines,
    IReadOnlyList<IkasPaymentDto> Payments,
    int InvoiceCount
);

/// <summary>One product line as the invoice's note names it.</summary>
/// <param name="Status">
/// ikas <c>OrderLineItemStatusEnum</c>. A line cancel leaves the order <c>CREATED</c> and its total as it was, so a
/// cancelled or refunded line is what keeps the order from being invoiced in full.
/// </param>
public sealed record IkasInvoiceSourceLine(string Name, decimal Quantity, string Status);

/// <summary>An invoice issued for an order, on its way to be recorded on it in ikas.</summary>
/// <param name="IsCompany">The buyer is a company — ikas records the invoice as COMPANY, else INDIVIDUAL.</param>
/// <param name="Pdf">The invoice itself: ikas keeps the file, not a link to it.</param>
/// <param name="ViewUrl">Where PayFlex shows the invoice — kept with it in ikas, for the shop.</param>
public sealed record IkasOrderInvoiceRecord(
    string OrderId,
    string InvoiceNumber,
    bool IsCompany,
    byte[] Pdf,
    string? ViewUrl,
    Guid Ettn
);

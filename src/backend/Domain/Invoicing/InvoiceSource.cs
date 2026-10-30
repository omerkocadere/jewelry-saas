using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>Where the sale an invoice is for was made.</summary>
public enum InvoiceSourceKind
{
    /// <summary>An order in one of the tenant's online sales channels.</summary>
    ChannelOrder = 1,

    /// <summary>A fiş rung up at the tenant's counter.</summary>
    SaleDocument = 2,
}

/// <summary>
/// What an invoice is for, as the invoice names it: an order in a sales channel, or a fiş — one or the other, never both.
/// </summary>
/// <remarks>
/// Made only through <see cref="Order"/> and <see cref="Sale"/>, so a source naming both an order and a fiş, or neither,
/// cannot be written.
/// </remarks>
public sealed record InvoiceSource
{
    private InvoiceSource(int tenantId, string number)
    {
        TenantId = tenantId;
        Number = number;
    }

    public int TenantId { get; }

    /// <summary>The sales channel of an order; null for a fiş.</summary>
    public MarketplaceChannel? Channel { get; private init; }

    /// <summary>The channel's id of the order; null for a fiş.</summary>
    public string? ExternalOrderId { get; private init; }

    /// <summary>The fiş; null for an order.</summary>
    public int? SaleDocumentId { get; private init; }

    /// <summary>The number the customer and the tenant see: the order's, or the fiş's.</summary>
    public string Number { get; }

    public InvoiceSourceKind Kind =>
        SaleDocumentId is null ? InvoiceSourceKind.ChannelOrder : InvoiceSourceKind.SaleDocument;

    /// <summary>An order in a tenant's sales channel.</summary>
    /// <param name="externalOrderId">The channel's id of the order.</param>
    /// <param name="orderNumber">The order number the customer and the tenant see.</param>
    public static InvoiceSource Order(
        int tenantId,
        MarketplaceChannel channel,
        string externalOrderId,
        string orderNumber
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalOrderId);
        return new InvoiceSource(tenantId, orderNumber) { Channel = channel, ExternalOrderId = externalOrderId };
    }

    /// <summary>A fiş rung up at the tenant's counter.</summary>
    /// <param name="documentNo">The fiş's own number (<c>SaleDocument.DocumentNo</c>).</param>
    public static InvoiceSource Sale(int tenantId, int saleDocumentId, string documentNo)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(saleDocumentId);
        return new InvoiceSource(tenantId, documentNo) { SaleDocumentId = saleDocumentId };
    }
}

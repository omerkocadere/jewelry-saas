using System.Text.RegularExpressions;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>Which of the two electronic invoices the buyer gets.</summary>
public enum InvoiceKind
{
    /// <summary>e-Arşiv: a buyer outside the e-Fatura system — every individual, and a company not registered in it.</summary>
    EArchive = 1,

    /// <summary>e-Fatura: a company registered in the e-Fatura system, delivered to its GİB mailbox.</summary>
    EInvoice = 2,
}

/// <summary>Who asked for the invoice.</summary>
public enum InvoiceOrigin
{
    Manual = 1,
    Automatic = 2,
}

public enum OrderInvoiceStatus
{
    /// <summary>
    /// Claimed, and sent or about to be — its outcome not known. A call that timed out stays here: the invoice may well
    /// exist at PayFlex, so it is asked about before anything is sent again.
    /// </summary>
    Pending = 1,

    /// <summary>PayFlex accepted it and is delivering it.</summary>
    Sent = 2,

    /// <summary>The invoice exists: delivered (PayFlex), or drawn (the demo).</summary>
    Issued = 3,

    /// <summary>Refused for good. Another attempt may be made.</summary>
    Failed = 4,

    /// <summary>
    /// Cannot be invoiced here as it stands — an order in another currency, or with nothing to invoice. Recorded so the
    /// automatic run does not try it every turn, and so the owner sees it; another attempt may be made.
    /// </summary>
    Unissuable = 5,

    /// <summary>The owner invoiced it elsewhere and said so: off the list of orders left without an invoice.</summary>
    InvoicedElsewhere = 6,
}

/// <summary>
/// An invoice for one of the shop's online orders — and the claim that stops a second one. The one thing about an order
/// that is kept: it carries no personal data, only the order's id and number, the money and what became of it.
/// </summary>
/// <remarks>
/// <para><b>The claim comes first.</b> The row is saved before PayFlex is called, and one order has one row per mode
/// (a unique index): two taps, two tabs, or a tap racing the automatic run cannot both send an invoice — the second
/// insert fails. Demo and test rows never stand in the way of a live one.</para>
/// <para><b>Nothing is sent twice blind.</b> A failed attempt is retried with a new <see cref="TrackNumber"/>, and only
/// once PayFlex said no for good; an attempt whose outcome is unknown stays <see cref="OrderInvoiceStatus.Pending"/>
/// until PayFlex is asked.</para>
/// <para><b>What was issued is kept with it</b> — the figures, the share, the products, the seller and the carrier as they
/// were — so a demo invoice drawn again tomorrow shows today's, whatever the owner changes in the meantime. The two lines
/// are not stored: they are the figures, split by <see cref="SpecialBasePlan.Lines"/>.</para>
/// </remarks>
public partial class OrderInvoice : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>How long a reason PayFlex gives is kept.</summary>
    public const int ErrorMessageMaxLength = 500;

    /// <summary>Room for PayFlex's codes and ours (<c>Invoicing.Order.UnsupportedCurrency</c>).</summary>
    public const int ErrorCodeMaxLength = 64;

    /// <summary>Room for the channel's id of an order — ikas's is a UUID.</summary>
    public const int ExternalOrderIdMaxLength = 64;

    public int TenantId { get; set; }

    public MarketplaceChannel Channel { get; private set; }

    /// <summary>The channel's id of the order.</summary>
    public string ExternalOrderId { get; private set; } = string.Empty;

    /// <summary>The order number the customer and the shop see.</summary>
    public string OrderNumber { get; private set; } = string.Empty;

    public InvoicingMode Mode { get; private set; }

    public InvoiceKind Kind { get; private set; }

    /// <summary>Billed to a tax number. Not personal data: the buyer's identity itself is read live from the channel.</summary>
    public bool BuyerIsCompany { get; private set; }

    public InvoiceOrigin Origin { get; private set; }

    public OrderInvoiceStatus Status { get; private set; }

    /// <summary>1 for the first attempt; each retry after a refusal adds one.</summary>
    public int Attempt { get; private set; }

    /// <summary>
    /// This attempt's own number at PayFlex (<c>TrackNumber</c>), sent as the invoice's ETTN too — new for each attempt,
    /// so a retry is never mistaken for the attempt it replaces.
    /// </summary>
    public Guid TrackNumber { get; private set; }

    /// <summary>The invoice's number: PayFlex's (a GİB number), or DEMO-… for the demo. Null until known.</summary>
    public string? InvoiceNumber { get; private set; }

    /// <summary>PayFlex's own id for the invoice.</summary>
    public long? ReferenceNumber { get; private set; }

    /// <summary>Where PayFlex shows the invoice.</summary>
    public string? ViewUrl { get; private set; }

    /// <summary>What the customer paid, VAT included.</summary>
    public decimal Total { get; private set; }

    public decimal LaborSharePercent { get; private set; }

    public decimal SpecialBase { get; private set; }

    public decimal VatAmount { get; private set; }

    public SellerIdentity Seller { get; private set; } = new();

    public ShippingCarrier Carrier { get; private set; } = new();

    /// <summary>The order's products, as the invoice's note names them.</summary>
    public List<InvoicedItem> Items { get; private set; } = [];

    /// <summary>The figures as they were issued, the invoice's two lines with them.</summary>
    public SpecialBasePlan Plan => new(Total, LaborSharePercent, SpecialBase, VatAmount, Items);

    public string? ErrorCode { get; private set; }

    /// <summary>PayFlex's reason for a refusal — any run of 10 or 11 digits (a VKN, a TCKN) masked.</summary>
    public string? ErrorMessage { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }

    /// <summary>When the invoice was recorded on the order in the channel (ikas). Live invoices only.</summary>
    public DateTimeOffset? ChannelRecordedAt { get; private set; }

    public byte[] RowVersion { get; set; } = [];

    private OrderInvoice() { }

    /// <summary>
    /// A first attempt at invoicing an order, claimed before anything is sent. The shop is named here: the automatic run
    /// has no signed-in shop to take it from.
    /// </summary>
    public static OrderInvoice Claim(
        int tenantId,
        MarketplaceChannel channel,
        string externalOrderId,
        string orderNumber,
        InvoicingMode mode,
        InvoiceKind kind,
        bool buyerIsCompany,
        InvoiceOrigin origin,
        SpecialBasePlan plan,
        SellerIdentity seller,
        ShippingCarrier carrier
    )
    {
        var invoice = new OrderInvoice
        {
            TenantId = tenantId,
            Channel = channel,
            ExternalOrderId = externalOrderId,
            OrderNumber = orderNumber,
            Mode = mode,
        };
        invoice.Begin(kind, buyerIsCompany, origin, plan, seller, carrier);
        return invoice;
    }

    /// <summary>
    /// An order that cannot be invoiced as it stands, recorded with why (<paramref name="reason"/>'s code) — so the run
    /// leaves it alone and the owner sees it. Carries no figures: there is no invoice to figure.
    /// </summary>
    public static OrderInvoice Unissuable(
        int tenantId,
        MarketplaceChannel channel,
        string externalOrderId,
        string orderNumber,
        InvoicingMode mode,
        InvoiceOrigin origin,
        Error reason
    ) =>
        new()
        {
            TenantId = tenantId,
            Channel = channel,
            ExternalOrderId = externalOrderId,
            OrderNumber = orderNumber,
            Mode = mode,
            Kind = InvoiceKind.EArchive,
            Origin = origin,
            Status = OrderInvoiceStatus.Unissuable,
            Attempt = 1,
            TrackNumber = Guid.CreateVersion7(),
            ErrorCode = Code(reason.Code),
        };

    /// <summary>Another attempt after PayFlex refused this one for good — re-figured, with a new track number.</summary>
    public void Retry(
        InvoiceKind kind,
        bool buyerIsCompany,
        InvoiceOrigin origin,
        SpecialBasePlan plan,
        SellerIdentity seller,
        ShippingCarrier carrier
    )
    {
        if (!IsUnresolved)
            throw new InvalidOperationException($"Only a refused or unissuable invoice is attempted again; this one is {Status}.");

        Begin(kind, buyerIsCompany, origin, plan, seller, carrier);
    }

    /// <summary>PayFlex accepted the invoice and is delivering it.</summary>
    public void MarkSent(string? invoiceNumber, long? referenceNumber, string? viewUrl)
    {
        EnsureStatus(OrderInvoiceStatus.Pending, OrderInvoiceStatus.Sent);
        Status = OrderInvoiceStatus.Sent;
        InvoiceNumber = invoiceNumber ?? InvoiceNumber;
        ReferenceNumber = referenceNumber ?? ReferenceNumber;
        ViewUrl = viewUrl ?? ViewUrl;
    }

    /// <summary>PayFlex reports the invoice delivered.</summary>
    public void MarkIssued(DateTimeOffset at, string? invoiceNumber, string? viewUrl)
    {
        EnsureStatus(OrderInvoiceStatus.Pending, OrderInvoiceStatus.Sent);
        Status = OrderInvoiceStatus.Issued;
        IssuedAt = at;
        InvoiceNumber = invoiceNumber ?? InvoiceNumber;
        ViewUrl = viewUrl ?? ViewUrl;
    }

    /// <summary>
    /// The demo's invoice: numbered from this row's id, so it needs no counter and never looks like a GİB number.
    /// </summary>
    /// <param name="shopYear">The year at the shop — the number carries it.</param>
    public void IssueAsDemo(DateTimeOffset at, int shopYear)
    {
        if (Mode != InvoicingMode.Simulation)
            throw new InvalidOperationException("Only the demo issues an invoice by itself.");
        if (Id <= 0)
            throw new InvalidOperationException("A demo invoice is numbered from its saved row.");

        EnsureStatus(OrderInvoiceStatus.Pending);
        Status = OrderInvoiceStatus.Issued;
        IssuedAt = at;
        InvoiceNumber = $"DEMO-{shopYear}-{Id:D6}";
    }

    /// <summary>PayFlex refused the invoice for good.</summary>
    public void MarkFailed(string code, string reason)
    {
        EnsureStatus(OrderInvoiceStatus.Pending, OrderInvoiceStatus.Sent);
        Status = OrderInvoiceStatus.Failed;
        ErrorCode = Code(code);
        ErrorMessage = Masked(reason);
    }

    /// <summary>The owner invoiced the order elsewhere — off the list of orders left without an invoice, for good.</summary>
    public void MarkInvoicedElsewhere()
    {
        EnsureStatus(OrderInvoiceStatus.Failed, OrderInvoiceStatus.Unissuable);
        Status = OrderInvoiceStatus.InvoicedElsewhere;
    }

    /// <summary>Refused or unissuable: the order still has no invoice, and the owner has something to do.</summary>
    public bool IsUnresolved => Status is OrderInvoiceStatus.Failed or OrderInvoiceStatus.Unissuable;

    /// <summary>The invoice was recorded on the order in the channel.</summary>
    public void MarkRecordedInChannel(DateTimeOffset at)
    {
        EnsureStatus(OrderInvoiceStatus.Issued);
        ChannelRecordedAt = at;
    }

    private static string Code(string code) => code.Length <= ErrorCodeMaxLength ? code : code[..ErrorCodeMaxLength];

    /// <summary>Any run of 10 or 11 digits — a VKN, a TCKN — masked, and the whole cut to <see cref="ErrorMessageMaxLength"/>.</summary>
    public static string Masked(string reason)
    {
        var masked = IdentityNumber().Replace(reason, "***").Trim();
        return masked.Length <= ErrorMessageMaxLength ? masked : masked[..ErrorMessageMaxLength];
    }

    private void Begin(
        InvoiceKind kind,
        bool buyerIsCompany,
        InvoiceOrigin origin,
        SpecialBasePlan plan,
        SellerIdentity seller,
        ShippingCarrier carrier
    )
    {
        Kind = kind;
        BuyerIsCompany = buyerIsCompany;
        Origin = origin;
        Status = OrderInvoiceStatus.Pending;
        Attempt++;
        TrackNumber = Guid.CreateVersion7();
        InvoiceNumber = null;
        ReferenceNumber = null;
        ViewUrl = null;
        ErrorCode = null;
        ErrorMessage = null;
        Total = plan.Total;
        LaborSharePercent = plan.LaborSharePercent;
        SpecialBase = plan.SpecialBase;
        VatAmount = plan.Vat;
        Items = [.. plan.Items];
        Seller = seller;
        Carrier = carrier;
    }

    private void EnsureStatus(params ReadOnlySpan<OrderInvoiceStatus> allowed)
    {
        if (!allowed.Contains(Status))
            throw new InvalidOperationException($"The invoice is {Status}; this step does not follow from it.");
    }

    [GeneratedRegex(@"(?<!\d)\d{10,11}(?!\d)")]
    private static partial Regex IdentityNumber();
}

using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>The shop's invoicing settings as the settings screen reads them. Never carries the PayFlex password.</summary>
/// <param name="LiveAllowed">This server issues real invoices. When false the live mode is shown, and locked.</param>
/// <param name="CanIssue">An invoice could be issued under these settings now.</param>
/// <param name="AutoIssueCheckedUntil">
/// How far the automatic run has looked — the moment it last got through every paid order. Long behind while automatic
/// invoicing is on and not halted, the run is not running.
/// </param>
/// <param name="AutoIssueHalt">Why the automatic run stopped for the shop, while it has.</param>
/// <param name="SpecialBaseCode">The special-base code every invoice carries — the law's, not a setting.</param>
/// <param name="VatPercent">VAT on the workmanship — the law's, not a setting.</param>
public sealed record InvoicingSettingsDto(
    InvoicingMode Mode,
    decimal? LaborSharePercent,
    InvoiceSellerDto Seller,
    InvoiceCarrierDto Carrier,
    PayFlexAccountDto? PayFlexAccount,
    bool AutoIssueEnabled,
    DateTimeOffset? AutoIssueSince,
    DateTimeOffset? AutoIssueCheckedUntil,
    AutoIssueHalt? AutoIssueHalt,
    DateTimeOffset? AutoIssueHaltedAt,
    bool LiveAllowed,
    bool CanIssue,
    string SpecialBaseCode,
    decimal VatPercent
)
{
    public static InvoicingSettingsDto From(InvoicingSettings? settings, bool liveAllowed, bool passwordOpens)
    {
        settings ??= new InvoicingSettings();
        return new InvoicingSettingsDto(
            settings.Mode,
            settings.LaborSharePercent,
            InvoiceSellerDto.From(settings.Seller),
            new InvoiceCarrierDto(settings.Carrier.Title, settings.Carrier.TaxNumber),
            settings.PayFlexAccount is { } account
                ? new PayFlexAccountDto(
                    account.Environment,
                    account.InstitutionId,
                    account.Username,
                    account.EArchivePrefix,
                    account.EInvoicePrefix,
                    account.SenderAlias,
                    settings.PayFlexVerifiedAt,
                    RequiresResave: !passwordOpens
                )
                : null,
            settings.AutoIssueEnabled,
            settings.AutoIssueSince,
            settings.AutoIssueCheckedUntil,
            settings.AutoIssueHalt,
            settings.AutoIssueHaltedAt,
            liveAllowed,
            settings.CanIssue().IsSuccess && (InvoicingSettings.EnvironmentOf(settings.Mode) is null || passwordOpens),
            GoldJewelryTax.SpecialBaseCode,
            GoldJewelryTax.VatPercent
        );
    }
}

/// <summary>The seller block every invoice prints.</summary>
/// <param name="TaxNumber">VKN (10 digits), or a sole trader's TCKN (11).</param>
/// <param name="WebAddress">The online store's address — an e-Arşiv internet sale names it.</param>
public sealed record InvoiceSellerDto(
    string Title,
    string TaxNumber,
    string TaxOffice,
    string AddressLine,
    string District,
    string City,
    string? Phone,
    string? Email,
    string WebAddress
)
{
    public static InvoiceSellerDto From(SellerIdentity seller) =>
        new(
            seller.Title,
            seller.TaxNumber,
            seller.TaxOffice,
            seller.AddressLine,
            seller.District,
            seller.City,
            seller.Phone,
            seller.Email,
            seller.WebAddress
        );

    public SellerIdentity ToSeller() =>
        new()
        {
            Title = Title.Trim(),
            TaxNumber = TaxNumber.Trim(),
            TaxOffice = TaxOffice.Trim(),
            AddressLine = AddressLine.Trim(),
            District = District.Trim(),
            City = City.Trim(),
            Phone = Phone.TrimToNull(),
            Email = Email.TrimToNull(),
            WebAddress = WebAddress.Trim(),
        };
}

/// <summary>The cargo company that carries the shop's online orders — an e-Arşiv internet sale names it.</summary>
/// <param name="TaxNumber">The carrier's VKN (10 digits), or a person's TCKN (11).</param>
public sealed record InvoiceCarrierDto(string Title, string TaxNumber)
{
    public ShippingCarrier ToCarrier() => new() { Title = Title.Trim(), TaxNumber = TaxNumber.Trim() };
}

/// <summary>The PayFlex account saved for the shop, without its password.</summary>
/// <param name="RequiresResave">The saved password will not open on this server — it has to be saved again.</param>
public sealed record PayFlexAccountDto(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string EArchivePrefix,
    string EInvoicePrefix,
    string SenderAlias,
    DateTimeOffset? VerifiedAt,
    bool RequiresResave
);

/// <summary>An order's invoice from KuyumSmart, in the shop's current mode.</summary>
/// <param name="ErrorCode">Why it has no invoice, when it has none: PayFlex's code, or ours for an unissuable order.</param>
/// <param name="ErrorMessage">Why PayFlex refused it, when it did — identity numbers masked.</param>
public sealed record OrderInvoiceStateDto(
    int Id,
    InvoicingMode Mode,
    OrderInvoiceStatus Status,
    InvoiceKind Kind,
    InvoiceOrigin Origin,
    int Attempt,
    string? InvoiceNumber,
    string? ViewUrl,
    DateTimeOffset? IssuedAt,
    InvoiceFiguresDto Figures,
    string? ErrorCode,
    string? ErrorMessage
)
{
    public static OrderInvoiceStateDto From(OrderInvoice invoice) =>
        new(
            invoice.Id,
            invoice.Mode,
            invoice.Status,
            invoice.Kind,
            invoice.Origin,
            invoice.Attempt,
            invoice.InvoiceNumber,
            invoice.ViewUrl,
            invoice.IssuedAt,
            InvoiceFiguresDto.Of(invoice.Total, invoice.LaborSharePercent, invoice.SpecialBase, invoice.VatAmount),
            invoice.ErrorCode,
            invoice.ErrorMessage
        );
}

/// <summary>The invoice an order would get — figured, not issued.</summary>
/// <param name="BuyerIsCompany">Billed to a tax number: an e-Fatura if the company is registered for it, else e-Arşiv.</param>
/// <param name="IsPaid">ikas reports the payment taken. An unpaid order can still be invoiced by hand, with a warning.</param>
public sealed record OrderInvoicePreviewDto(InvoicingMode Mode, bool BuyerIsCompany, bool IsPaid, InvoiceFiguresDto Figures);

/// <summary>An invoice's money as the invoice prints it — its two lines, the gold and the workmanship — and the rule behind it.</summary>
/// <param name="Total">What the customer paid, VAT included — the invoice's total.</param>
/// <param name="LaborSharePercent">The share of the total that is workmanship.</param>
/// <param name="LaborGross">That share: the workmanship line and its VAT.</param>
public sealed record InvoiceFiguresDto(
    decimal Total,
    decimal LaborSharePercent,
    decimal LaborGross,
    decimal Vat,
    IReadOnlyList<OrderInvoiceLineDto> Lines
)
{
    public static InvoiceFiguresDto Of(decimal total, decimal laborSharePercent, decimal specialBase, decimal vat) =>
        new(
            total,
            laborSharePercent,
            specialBase + vat,
            vat,
            [.. SpecialBasePlan.LinesOf(total, specialBase, vat).Select(OrderInvoiceLineDto.From)]
        );
}

/// <summary>One of an invoice's two lines.</summary>
/// <param name="Amount">The line without its VAT — what the invoice prints for it.</param>
public sealed record OrderInvoiceLineDto(InvoiceLineKind Kind, decimal Amount, decimal VatPercent, decimal Vat)
{
    public static OrderInvoiceLineDto From(OrderInvoiceLine line) => new(line.Kind, line.Amount, line.VatPercent, line.Vat);
}

/// <summary>An online order left without an invoice: refused by PayFlex, or not invoiceable here.</summary>
/// <param name="OrderId">ikas's id — the drawer opens with it.</param>
/// <param name="ErrorCode">PayFlex's code for a refusal, or ours for an unissuable order.</param>
/// <param name="ErrorMessage">PayFlex's own words for a refusal, identity numbers masked.</param>
/// <param name="Total">What the invoice would have come to. Nothing for an unissuable order, which was never figured.</param>
/// <param name="At">When it was last tried.</param>
public sealed record UnresolvedOrderInvoiceDto(
    int Id,
    string OrderId,
    string OrderNumber,
    OrderInvoiceStatus Status,
    InvoiceOrigin Origin,
    string? ErrorCode,
    string? ErrorMessage,
    decimal Total,
    DateTimeOffset At
);

/// <summary>An invoice's PDF, ready to hand to the browser.</summary>
public sealed record OrderInvoiceFile(byte[] Content, string FileName);

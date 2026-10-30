using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>The tenant's invoicing settings as the owner's settings screen reads them.</summary>
/// <remarks>
/// The owner sets the rule, the seller and the carrier, and switches the automatic run. Where the invoices go and the PayFlex
/// account behind them are the platform's to set (<c>TenantInvoicingDto</c>) — the owner is only told the mode, and whether
/// an invoice can go out now.
/// </remarks>
/// <param name="Mode">Where the tenant's invoices go. Set by the platform; read here to say what the automatic run would do.</param>
/// <param name="CanIssueOnline">
/// An online order's invoice could be issued under these settings now: the share, the seller with its site and the
/// carrier set, a mode this server allows, and an account whose password opens and that has an internet-sale prefix.
/// The automatic run can be switched on only then.
/// </param>
/// <param name="CanIssueCounter">
/// A fiş's invoice could be issued under these settings now: the seller set, a mode this server allows, and an account
/// whose password opens and that has a counter prefix.
/// </param>
/// <param name="AutoIssueCheckedUntil">
/// The moment the automatic run last got through every paid order — or it was switched on, until a turn has
/// (<see cref="InvoicingSettings.AutoIssueLookedAt"/>). What the screen prints as "checked until"; whether that is too
/// long ago is <paramref name="AutoIssueStalled"/>'s to say.
/// </param>
/// <param name="AutoIssueStalled">
/// The automatic run is on and not halted, and has not got through a turn for three turns' time: it is not running.
/// Judged here, when the settings are read, by the server's clock and the run's own schedule
/// (<see cref="InvoicingSettings.AutoIssueStalled"/>).
/// </param>
/// <param name="AutoIssueHalt">Why the automatic run stopped for the tenant, while it has.</param>
/// <param name="OnlineItemName">What an online order's invoice calls what was sold. Empty for a tenant with no online orders.</param>
/// <param name="SpecialBaseCode">The special-base code a counter gold invoice carries — the law's, not a setting.</param>
/// <param name="ExemptionCode">The exemption code an online order's gold carries — the law's, not a setting.</param>
/// <param name="VatPercent">The VAT rate an invoice starts from — the law's, not a setting.</param>
public sealed record InvoicingSettingsDto(
    InvoicingMode Mode,
    decimal? LaborSharePercent,
    string OnlineItemName,
    InvoiceSellerDto Seller,
    InvoiceCarrierDto Carrier,
    bool AutoIssueEnabled,
    DateTimeOffset? AutoIssueSince,
    DateTimeOffset? AutoIssueCheckedUntil,
    bool AutoIssueStalled,
    AutoIssueHalt? AutoIssueHalt,
    DateTimeOffset? AutoIssueHaltedAt,
    bool CanIssueOnline,
    bool CanIssueCounter,
    string SpecialBaseCode,
    string ExemptionCode,
    decimal VatPercent
)
{
    /// <param name="now">The moment the settings are read at — what "the run is not running" is judged against.</param>
    public static InvoicingSettingsDto From(
        InvoicingSettings? settings,
        bool liveAllowed,
        bool passwordOpens,
        DateTimeOffset now
    )
    {
        settings ??= new InvoicingSettings();
        return new InvoicingSettingsDto(
            settings.Mode,
            settings.LaborSharePercent,
            settings.OnlineItemName,
            InvoiceSellerDto.From(settings.Seller),
            new InvoiceCarrierDto(settings.Carrier.Title, settings.Carrier.TaxNumber),
            settings.AutoIssueEnabled,
            settings.AutoIssueSince,
            settings.AutoIssueLookedAt,
            settings.AutoIssueStalled(now),
            settings.AutoIssueHalt,
            settings.AutoIssueHaltedAt,
            settings.CanIssueNow(InvoiceSourceKind.ChannelOrder, liveAllowed, passwordOpens),
            settings.CanIssueNow(InvoiceSourceKind.SaleDocument, liveAllowed, passwordOpens),
            TaxScheme.GoldSpecialBase.ReasonCode()!,
            TaxScheme.GoldExempt.ReasonCode()!,
            TaxSchemes.DefaultVatPercent
        );
    }
}

/// <summary>The seller block every invoice prints.</summary>
/// <param name="TaxNumber">VKN (10 digits), or a sole trader's TCKN (11).</param>
/// <param name="WebAddress">The online store's address — an e-Arşiv internet sale names it. Empty for a tenant with no online store.</param>
public sealed record InvoiceSellerDto(
    string Title,
    string TaxNumber,
    string TaxOffice,
    string AddressLine,
    string District,
    string City,
    string? Phone,
    string? Email,
    string? WebAddress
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
            WebAddress = BareWebAddress(WebAddress),
        };

    /// <summary>
    /// The address as an internet sale's invoice prints it — <c>www.tenant.com</c>, with no scheme and no closing slash
    /// — whether the owner typed it that way or pasted it from a browser's address bar. Empty for none.
    /// </summary>
    public static string BareWebAddress(string? address)
    {
        var bare = address?.Trim() ?? string.Empty;
        foreach (var scheme in (ReadOnlySpan<string>)["https://", "http://"])
        {
            if (bare.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                bare = bare[scheme.Length..];
                break;
            }
        }

        return bare.TrimEnd('/');
    }
}

/// <summary>
/// The cargo company that carries the tenant's online orders — an e-Arşiv internet sale names it. Both empty for a
/// tenant that ships nothing.
/// </summary>
/// <param name="TaxNumber">The carrier's VKN (10 digits), or a person's TCKN (11).</param>
public sealed record InvoiceCarrierDto(string? Title, string? TaxNumber)
{
    public ShippingCarrier ToCarrier() =>
        new() { Title = Title?.Trim() ?? string.Empty, TaxNumber = TaxNumber?.Trim() ?? string.Empty };
}

/// <summary>A sale's invoice from KuyumSmart, in the tenant's current mode.</summary>
/// <param name="ErrorCode">
/// Why it has no invoice, when it has none, as KuyumSmart files it — the screens decide by it: a refusal under PayFlex's
/// code or ours for it (<see cref="PayFlexAnswer.Code"/>), an attempt that never arrived, or an order that cannot be
/// invoiced here. Never shown as PayFlex's.
/// </param>
/// <param name="PayFlexCode">The code PayFlex refused it under, as PayFlex gave it — held after the refusal, still; null when it is not refused, or PayFlex gave none.</param>
/// <param name="ErrorMessage">Why PayFlex refused it, when it did — identity numbers masked.</param>
/// <param name="Closure">What the channel says became of the order, when it cancelled or refunded it; null for none, and for a fiş.</param>
/// <param name="ClosureOpen">The closure is one the owner answers for and has not dealt with yet — the invoice stands at GİB (<see cref="Invoice.InClosureTab"/>).</param>
public sealed record InvoiceStateDto(
    int Id,
    InvoicingMode Mode,
    InvoiceStatus Status,
    InvoiceKind Kind,
    InvoiceOrigin Origin,
    int Attempt,
    string? InvoiceNumber,
    string? ViewUrl,
    DateTimeOffset? IssuedAt,
    InvoiceFiguresDto Figures,
    string? ErrorCode,
    string? PayFlexCode,
    string? ErrorMessage,
    OrderClosure? Closure,
    bool ClosureOpen
)
{
    public static InvoiceStateDto From(Invoice invoice) =>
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
            InvoiceFiguresDto.Of(invoice.Plan),
            invoice.ErrorCode,
            // Held after a refusal it was figured, so its total is not nil; held as unissuable, the code is ours.
            invoice is { Status: InvoiceStatus.Failed or InvoiceStatus.Deferred, Total: > 0, ErrorCode: { } code }
            && code != Invoice.NeverArrivedCode
                ? PayFlexCodes.AsGiven(code)
                : null,
            invoice.ErrorMessage,
            invoice.ChannelClosure,
            invoice.InClosureTab
        );
}

/// <summary>One row of the tenant's invoice list: what was invoiced, how far it has come, and for how much.</summary>
/// <param name="SourceNumber">The number the tenant sees: the fiş's, or the order's.</param>
/// <param name="SaleDocumentId">The fiş invoiced; null for an order.</param>
/// <param name="ExternalOrderId">The online order invoiced — the channel's id of it; null for a fiş.</param>
/// <param name="InvoiceNumber">The invoice's own number; null until it has one.</param>
/// <param name="At">When the invoice was issued, or — one that never was — when it was attempted.</param>
/// <param name="ErrorCode">Why it has no invoice, when it has none.</param>
/// <param name="Closure">What the channel says became of the order, when it cancelled or refunded it; null for none, and for a fiş.</param>
public sealed record InvoiceListItemDto(
    int Id,
    InvoiceSourceKind Source,
    string SourceNumber,
    int? SaleDocumentId,
    string? ExternalOrderId,
    InvoicingMode Mode,
    InvoiceStatus Status,
    InvoiceKind Kind,
    InvoiceOrigin Origin,
    string? InvoiceNumber,
    bool BuyerIsCompany,
    decimal Total,
    DateTimeOffset At,
    string? ErrorCode,
    OrderClosure? Closure
);

/// <summary>An invoice's money as the invoice prints it — its lines — and the rule behind it.</summary>
/// <param name="Scheme">How it is taxed: by the special base of gold or of silver, or on all of it.</param>
/// <param name="Total">What the customer paid, VAT included — the invoice's total.</param>
/// <param name="LaborSharePercent">The share of the total that is workmanship. Null on a standard invoice, which has no such split.</param>
/// <param name="VatPercent">The rate the taxed part carries.</param>
public sealed record InvoiceFiguresDto(
    TaxScheme Scheme,
    decimal Total,
    decimal? LaborSharePercent,
    decimal VatPercent,
    decimal Vat,
    IReadOnlyList<InvoiceLineDto> Lines
)
{
    public static InvoiceFiguresDto Of(InvoicePlan plan)
    {
        var special = plan as SpecialBasePlan;
        return new InvoiceFiguresDto(
            plan.Scheme,
            plan.Total,
            special?.LaborSharePercent,
            plan.VatPercent,
            plan.Vat,
            [.. plan.Lines.Select(InvoiceLineDto.From)]
        );
    }
}

/// <summary>One of an invoice's lines.</summary>
/// <param name="Name">What the invoice prints for it: the metal, the workmanship, or the piece sold.</param>
/// <param name="Amount">The line without its VAT.</param>
public sealed record InvoiceLineDto(InvoiceLineKind Kind, string Name, decimal Amount, decimal VatPercent, decimal Vat)
{
    public static InvoiceLineDto From(InvoiceLine line) =>
        new(line.Kind, line.Name, line.Amount, line.VatPercent, line.Vat);
}

/// <summary>An invoice's PDF, ready to hand to the browser.</summary>
public sealed record InvoiceFile(byte[] Content, string FileName);

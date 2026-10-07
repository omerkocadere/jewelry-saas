using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>The shop's invoicing settings as the settings screen reads them. Never carries the PayFlex password.</summary>
/// <param name="LiveAllowed">This server issues real invoices. When false the live mode is shown, and locked.</param>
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
/// How far the automatic run has looked — the moment it last got through every paid order. Long behind while automatic
/// invoicing is on and not halted, the run is not running.
/// </param>
/// <param name="AutoIssueHalt">Why the automatic run stopped for the shop, while it has.</param>
/// <param name="OnlineItemName">What an online order's invoice calls what was sold. Empty for a shop with no online orders.</param>
/// <param name="SpecialBaseCode">The special-base code a counter gold invoice carries — the law's, not a setting.</param>
/// <param name="ExemptionCode">The exemption code an online order's gold carries — the law's, not a setting.</param>
/// <param name="VatPercent">The VAT rate an invoice starts from — the law's, not a setting.</param>
public sealed record InvoicingSettingsDto(
    InvoicingMode Mode,
    decimal? LaborSharePercent,
    string OnlineItemName,
    InvoiceSellerDto Seller,
    InvoiceCarrierDto Carrier,
    PayFlexAccountDto? PayFlexAccount,
    bool AutoIssueEnabled,
    DateTimeOffset? AutoIssueSince,
    DateTimeOffset? AutoIssueCheckedUntil,
    AutoIssueHalt? AutoIssueHalt,
    DateTimeOffset? AutoIssueHaltedAt,
    bool LiveAllowed,
    bool CanIssueOnline,
    bool CanIssueCounter,
    string SpecialBaseCode,
    string ExemptionCode,
    decimal VatPercent
)
{
    public static InvoicingSettingsDto From(InvoicingSettings? settings, bool liveAllowed, bool passwordOpens)
    {
        settings ??= new InvoicingSettings();
        return new InvoicingSettingsDto(
            settings.Mode,
            settings.LaborSharePercent,
            settings.OnlineItemName,
            InvoiceSellerDto.From(settings.Seller),
            new InvoiceCarrierDto(settings.Carrier.Title, settings.Carrier.TaxNumber),
            settings.PayFlexAccount is { } account
                ? new PayFlexAccountDto(
                    account.Environment,
                    account.InstitutionId,
                    account.Username,
                    account.OnlineEArchivePrefix,
                    account.CounterEArchivePrefix,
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
            CanIssue(InvoiceSourceKind.ChannelOrder),
            CanIssue(InvoiceSourceKind.SaleDocument),
            TaxScheme.GoldSpecialBase.ReasonCode()!,
            TaxScheme.GoldExempt.ReasonCode()!,
            TaxSchemes.DefaultVatPercent
        );

        // What the settings themselves allow, and what this server and the saved account add to it: a live mode only
        // where live invoices are issued, and — in a PayFlex mode — a password that opens and an e-Arşiv prefix for
        // where the sale is made. A person's invoice is always an e-Arşiv one, so without that prefix nothing goes out.
        bool CanIssue(InvoiceSourceKind source) =>
            settings.CanIssue(source).IsSuccess
            && (settings.Mode != InvoicingMode.PayFlexLive || liveAllowed)
            && (
                InvoicingSettings.EnvironmentOf(settings.Mode) is null
                || (passwordOpens && settings.PayFlexAccount?.PrefixFor(InvoiceKind.EArchive, source) is not null)
            );
    }
}

/// <summary>The seller block every invoice prints.</summary>
/// <param name="TaxNumber">VKN (10 digits), or a sole trader's TCKN (11).</param>
/// <param name="WebAddress">The online store's address — an e-Arşiv internet sale names it. Empty for a shop with no online store.</param>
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
    /// The address as an internet sale's invoice prints it — <c>www.shop.com</c>, with no scheme and no closing slash —
    /// whether the owner typed it that way or pasted it from a browser's address bar. Empty for none.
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
/// The cargo company that carries the shop's online orders — an e-Arşiv internet sale names it. Both empty for a shop
/// that ships nothing.
/// </summary>
/// <param name="TaxNumber">The carrier's VKN (10 digits), or a person's TCKN (11).</param>
public sealed record InvoiceCarrierDto(string? Title, string? TaxNumber)
{
    public ShippingCarrier ToCarrier() => new() { Title = Title?.Trim() ?? string.Empty, TaxNumber = TaxNumber?.Trim() ?? string.Empty };
}

/// <summary>The PayFlex account saved for the shop, without its password.</summary>
/// <param name="OnlineEArchivePrefix">The e-Arşiv prefix of its online orders' invoices — an internet-sale prefix. Null when it has none.</param>
/// <param name="CounterEArchivePrefix">The e-Arşiv prefix of its counter sales' invoices — a normal-sale prefix. Null when it has none.</param>
/// <param name="RequiresResave">The saved password will not open on this server — it has to be saved again.</param>
public sealed record PayFlexAccountDto(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string? OnlineEArchivePrefix,
    string? CounterEArchivePrefix,
    string EInvoicePrefix,
    string SenderAlias,
    DateTimeOffset? VerifiedAt,
    bool RequiresResave
);

/// <summary>An order's invoice from KuyumSmart, in the shop's current mode.</summary>
/// <param name="ErrorCode">Why it has no invoice, when it has none: PayFlex's code, or ours for an unissuable order.</param>
/// <param name="ErrorMessage">Why PayFlex refused it, when it did — identity numbers masked.</param>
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
    string? ErrorMessage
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
            invoice.ErrorMessage
        );
}

/// <summary>An invoice's money as the invoice prints it — its lines — and the rule behind it.</summary>
/// <param name="Scheme">How it is taxed: by the special base of gold or of silver, or on all of it.</param>
/// <param name="Total">What the customer paid, VAT included — the invoice's total.</param>
/// <param name="LaborSharePercent">The share of the total that is workmanship. Null on a standard invoice, which has no such split.</param>
/// <param name="LaborGross">That share: the workmanship line and its VAT. Null on a standard invoice.</param>
/// <param name="VatPercent">The rate the taxed part carries.</param>
public sealed record InvoiceFiguresDto(
    TaxScheme Scheme,
    decimal Total,
    decimal? LaborSharePercent,
    decimal? LaborGross,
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
            special?.LaborGross,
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
    public static InvoiceLineDto From(InvoiceLine line) => new(line.Kind, line.Name, line.Amount, line.VatPercent, line.Vat);
}

/// <summary>An invoice's PDF, ready to hand to the browser.</summary>
public sealed record InvoiceFile(byte[] Content, string FileName);

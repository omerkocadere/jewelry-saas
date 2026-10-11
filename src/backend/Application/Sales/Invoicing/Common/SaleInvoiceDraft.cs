using System.Globalization;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>
/// What the one who issues a fiş's invoice may change before it goes: the workmanship share and the VAT rate. Left
/// <c>null</c>, each takes its default — the shop's share, and the law's rate.
/// </summary>
public sealed record SaleInvoiceTerms(decimal? LaborSharePercent, decimal? VatPercent)
{
    /// <summary>Nothing changed: the invoice as the shop's settings would cut it.</summary>
    public static readonly SaleInvoiceTerms Defaults = new(null, null);
}

/// <summary>
/// Everything about a fiş's invoice but its figures: how it is taxed, who it is issued to, what was sold and what it
/// came to. The preview shows it while the share is still being typed.
/// </summary>
/// <param name="Total">What the goods sold came to, VAT included — the invoice's total.</param>
/// <param name="DefaultLaborSharePercent">The shop's own share, when it has set one. Null on a standard invoice, which has no such split.</param>
public sealed record SaleInvoiceBasis(
    TaxScheme Scheme,
    InvoiceBuyer Buyer,
    IReadOnlyList<InvoicedItem> Items,
    decimal Total,
    DisplayCurrency Currency,
    decimal? DefaultLaborSharePercent
)
{
    /// <summary>The share the figures are worked out at under <paramref name="terms"/>; null where none is known, or none applies.</summary>
    public decimal? LaborSharePercentUnder(SaleInvoiceTerms terms) =>
        Scheme.IsSpecialBase() ? terms.LaborSharePercent ?? DefaultLaborSharePercent : null;

    /// <summary>The rate the figures are worked out at under <paramref name="terms"/>.</summary>
    public static decimal VatPercentUnder(SaleInvoiceTerms terms) => terms.VatPercent ?? TaxSchemes.DefaultVatPercent;

    /// <summary>The figures under <paramref name="terms"/> — or why there are none yet.</summary>
    public Result<InvoicePlan> Plan(SaleInvoiceTerms terms)
    {
        var vatPercent = VatPercentUnder(terms);
        var currency = Currency.ToString();

        if (!Scheme.IsSpecialBase())
        {
            var standard = StandardPlan.Create(currency, vatPercent, Items);
            return standard.IsFailure ? Result.Failure<InvoicePlan>(standard.Error) : standard.Value;
        }

        if (LaborSharePercentUnder(terms) is not { } share)
            return Result.Failure<InvoicePlan>(InvoicingErrors.SaleLaborShareRequired);

        var special = SpecialBasePlan.Create(Scheme, Total, currency, share, vatPercent, Items);
        return special.IsFailure ? Result.Failure<InvoicePlan>(special.Error) : special.Value;
    }
}

/// <summary>
/// The invoice a fiş would get under the shop's settings — or why it gets none. Figured, not issued: the preview shows
/// it, and the issuer claims it.
/// </summary>
/// <remarks>
/// <para><b>How it is taxed comes from the fiş's kind</b>, which the counter already settled (<see cref="SaleKind"/> —
/// a fiş is of exactly one). Gold — jewelry, coins and bars alike, the owner's rule — is gold's special base; silver is
/// silver's; a fixed-cost piece, a watch or an accessory, is a standard sale taxed on all of it.</para>
/// <para><b>What it comes to is what was sold</b>: the goods lines, and none of the money — change handed back is a line
/// of the fiş and no part of the sale.</para>
/// <para><b>Who it is issued to is the fiş's customer</b>, read from their card as it is now. A person with no TCKN on
/// their card is GİB's unidentified person; nobody is made to give one. A company is billed to a tax number or not at
/// all.</para>
/// <para>Pure: what it figures depends on its arguments alone.</para>
/// </remarks>
public static class SaleInvoiceDraft
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <param name="customer">The fiş's customer; null when it names none.</param>
    /// <param name="coinCodes">The catalog code of every coin on the fiş, by its id — a coin line names itself by it.</param>
    public static Result<InvoiceDraft> Prepare(
        InvoicingSettings settings,
        SaleDocument document,
        Counterparty? counterparty,
        IReadOnlyDictionary<int, string> coinCodes,
        SaleInvoiceTerms terms
    )
    {
        var basis = BasisOf(settings, document, counterparty, coinCodes);
        if (basis.IsFailure)
            return Result.Failure<InvoiceDraft>(basis.Error);

        var plan = basis.Value.Plan(terms);
        return plan.IsFailure
            ? Result.Failure<InvoiceDraft>(plan.Error)
            : new InvoiceDraft(plan.Value, basis.Value.Buyer, document.OccurredAt, Payment: null);
    }

    /// <summary>
    /// What can be said of the invoice's number before PayFlex is asked anything — the refusal, when the account has
    /// nothing to number it from. A person's invoice is always an e-Arşiv, so an account with no counter prefix cannot
    /// number it — and the preview says so, rather than the issue after the button was pressed. A company's may be an
    /// e-Fatura, numbered from another prefix; only PayFlex knows which, and that is left to the issue. The demo numbers
    /// its own.
    /// </summary>
    /// <remarks>Asked once the settings are known to be ready: a PayFlex mode then has its account.</remarks>
    private static Result EnsureCanBeNumbered(InvoicingSettings settings, InvoiceBuyer buyer) =>
        buyer.IsCompany || InvoicingSettings.EnvironmentOf(settings.Mode) is null
            ? Result.Success()
            : settings.PayFlexAccount!.RequirePrefix(InvoiceKind.EArchive, InvoiceSourceKind.SaleDocument);

    /// <summary>
    /// Everything but the figures — or why the fiş gets no invoice: its own reason first, then the shop's settings, then
    /// the customer's card.
    /// </summary>
    public static Result<SaleInvoiceBasis> BasisOf(
        InvoicingSettings settings,
        SaleDocument document,
        Counterparty? counterparty,
        IReadOnlyDictionary<int, string> coinCodes
    )
    {
        if (SaleInvoiceRules.Refusal(SaleInvoiceFacts.Of(document)) is { } refusal)
            return Result.Failure<SaleInvoiceBasis>(refusal);

        if (settings.CanIssue(InvoiceSourceKind.SaleDocument) is { IsFailure: true } notReady)
            return Result.Failure<SaleInvoiceBasis>(notReady.Error);

        // The rule let a fiş through only with a customer on it; one whose card is gone altogether names nobody.
        if (counterparty is null)
            return Result.Failure<SaleInvoiceBasis>(InvoicingErrors.SaleCounterpartyRequired);

        var buyer = BuyerOf(counterparty);
        if (buyer.IsFailure)
            return Result.Failure<SaleInvoiceBasis>(buyer.Error);

        if (EnsureCanBeNumbered(settings, buyer.Value) is { IsFailure: true } unnumbered)
            return Result.Failure<SaleInvoiceBasis>(unnumbered.Error);

        var scheme = SchemeOf(document.Kind);
        var goods = document.Items.Where(item => item.Kind.ItemToGoodsKind() is not null).ToList();

        return new SaleInvoiceBasis(
            scheme,
            buyer.Value,
            // A line of its own needs its price; a name in the note does not carry one.
            [
                .. goods.Select(item => new InvoicedItem
                {
                    Name = NameOf(item, coinCodes),
                    Quantity = item.Quantity,
                    Total = scheme.IsSpecialBase() ? null : item.LineTotal,
                }),
            ],
            goods.Sum(item => item.LineTotal),
            document.Currency,
            scheme.IsSpecialBase() ? settings.LaborSharePercent : null
        );
    }

    /// <summary>How a fiş of <paramref name="kind"/> is taxed.</summary>
    public static TaxScheme SchemeOf(SaleKind kind) =>
        kind switch
        {
            SaleKind.Gold => TaxScheme.GoldSpecialBase,
            SaleKind.Silver => TaxScheme.SilverSpecialBase,
            SaleKind.FixedCost => TaxScheme.Standard,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "This kind of fiş has no tax scheme. Say how it is invoiced."
            ),
        };

    /// <summary>
    /// The buyer an invoice is issued to, from the customer's card. A company is billed to its VKN — or, a sole trader,
    /// the TCKN it is taxed under, who is a person on the invoice too — and to nothing else: a card with neither is
    /// refused. A person without a valid TCKN is GİB's unidentified person.
    /// </summary>
    public static Result<InvoiceBuyer> BuyerOf(Counterparty counterparty) =>
        IdentityOf(counterparty) is { } identity
            ? Named(counterparty, identity)
            : Result.Failure<InvoiceBuyer>(InvoicingErrors.SaleCounterpartyTaxNumberInvalid);

    /// <summary>
    /// The buyer of an invoice already issued, as their card reads now. Never refused: the invoice is there, whatever
    /// has been taken off the card since — a company left with no tax number is drawn without one.
    /// </summary>
    public static InvoiceBuyer BuyerAsIssued(Counterparty counterparty) =>
        Named(counterparty, IdentityOf(counterparty) ?? "-");

    /// <summary>The number the card bills to; null for a company whose card has none that could be one.</summary>
    private static string? IdentityOf(Counterparty counterparty) =>
        counterparty.Type == CounterpartyType.Corporate
            ? InvoiceBuyer.TaxNumberOf(counterparty.TaxNumber)
            : InvoiceBuyer.PersonIdOf(counterparty.NationalId);

    private static InvoiceBuyer Named(Counterparty counterparty, string identity)
    {
        var (first, family) = InvoiceParty.SplitName(counterparty.FullName);
        var company = counterparty.Type == CounterpartyType.Corporate;

        return new InvoiceBuyer(
            identity,
            company ? counterparty.FullName : null,
            first,
            family,
            company ? counterparty.TaxOffice.TrimToNull() : null,
            counterparty.Address.TrimToNull() ?? "-",
            // The card keeps no district of its own.
            "-",
            counterparty.City.TrimToNull() ?? "-",
            "Türkiye",
            counterparty.Email.TrimToNull(),
            counterparty.PhoneNumber.TrimToNull()
        );
    }

    /// <summary>
    /// What a line is called on the invoice. Turkish, like the invoice: a piece by its own name, a coin by the name the
    /// trade knows it by, metal by weight by what it is and its karat.
    /// </summary>
    private static string NameOf(SaleDocumentItem item, IReadOnlyDictionary<int, string> coinCodes) =>
        item.Kind switch
        {
            null => item.ProductName.TrimToNull() ?? item.ProductCode.TrimToNull() ?? "Ürün",
            ValuableKind.GoldCoin => item.GoldCoinId is { } id && coinCodes.TryGetValue(id, out var code)
                ? CoinName(code)
                : "Sarrafiye",
            // The tax code's own word for what the counter hands out by the gram — see TaxScheme.GoldExempt.
            ValuableKind.Gold => $"Külçe Altın{KaratOf(item)} (gr)",
            ValuableKind.SilverBar => "Külçe Gümüş (gr)",
            _ => throw new InvalidOperationException($"A {item.Kind} line is money, not something sold."),
        };

    private static string KaratOf(SaleDocumentItem item) =>
        item.Purity is { } purity ? $" {((int)purity).ToString(Turkish)} Ayar" : string.Empty;

    /// <summary>The sarrafiye catalog's codes in the trade's own words; a code this side does not know is plain sarrafiye.</summary>
    private static string CoinName(string code) =>
        code switch
        {
            GoldCoinCatalog.CeyrekEski => "Eski Çeyrek",
            GoldCoinCatalog.CeyrekYeni => "Yeni Çeyrek",
            GoldCoinCatalog.YarimEski => "Eski Yarım",
            GoldCoinCatalog.YarimYeni => "Yeni Yarım",
            GoldCoinCatalog.TamEski => "Eski Tam",
            GoldCoinCatalog.TamYeni => "Yeni Tam",
            GoldCoinCatalog.AtaEski => "Eski Ata",
            GoldCoinCatalog.AtaYeni => "Yeni Ata",
            GoldCoinCatalog.GremseEski => "Eski Gremse",
            GoldCoinCatalog.GremseYeni => "Yeni Gremse",
            GoldCoinCatalog.BesibirlikEski => "Eski Ata 5",
            GoldCoinCatalog.BesibirlikYeni => "Yeni Ata 5",
            GoldCoinCatalog.Resat => "Reşat",
            GoldCoinCatalog.Hamit => "Hamit",
            _ => "Sarrafiye",
        };
}

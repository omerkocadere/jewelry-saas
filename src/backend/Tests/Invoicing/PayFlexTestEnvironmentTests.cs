using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;
using Xunit.Abstractions;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The real PayFlex test environment, asked what the vendor document leaves open: whether the account and its prefixes
/// check out, whether a special-base invoice under code 805 is taken, and what an inquiry and a download answer.
/// </summary>
/// <remarks>
/// Opt-in: runs only with <c>PAYFLEX_TEST_INSTITUTION</c>, <c>PAYFLEX_TEST_USERNAME</c> and <c>PAYFLEX_TEST_PASSWORD</c>
/// set in the environment — never committed, never in CI. It issues test invoices in PayFlex's test environment, which
/// reach neither GİB nor a real person (a stand-in buyer, delivered on paper).
/// </remarks>
public class PayFlexTestEnvironmentTests(ITestOutputHelper output)
{
    private static PayFlexCredentials? Credentials =>
        long.TryParse(System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_INSTITUTION"), out var institution)
        && System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_USERNAME") is { Length: > 0 } username
        && System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_PASSWORD") is { Length: > 0 } password
            ? new PayFlexCredentials(PayFlexEnvironment.Test, institution, username, password)
            : null;

    /// <summary>Runs only when the PayFlex test account is in the environment.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    private sealed class RequiresPayFlexTestFactAttribute : FactAttribute
    {
        public override string? Skip
        {
            get => Credentials is null ? "PayFlex test account not in the environment" : base.Skip;
            set => base.Skip = value;
        }
    }

    private PayFlexClient Client() =>
        new(
            new PayFlexChannels(Microsoft.Extensions.Options.Options.Create(new InvoicingOptions())),
            new OutputLogger(output)
        );

    /// <summary>The client's own log lines — the operation and PayFlex's code, never a body — in the test's output.</summary>
    private sealed class OutputLogger(ITestOutputHelper output) : Microsoft.Extensions.Logging.ILogger<PayFlexClient>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => output.WriteLine($"[{logLevel}] {formatter(state, exception)}");
    }

    /// <summary>An e-Arşiv prefix for internet sales — in the test institution, ARI. Its KGA is for normal sales.</summary>
    private static readonly string EArchivePrefix =
        System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_EARCHIVE_PREFIX") ?? "ARI";

    /// <summary>An e-Arşiv prefix for normal sales — what a fiş rung up at the counter is numbered from. In the test institution, KGA.</summary>
    private static readonly string CounterEArchivePrefix =
        System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_COUNTER_EARCHIVE_PREFIX") ?? "KGA";

    private static readonly string EInvoicePrefix =
        System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_EINVOICE_PREFIX") ?? "KGF";

    /// <summary>The account's prefixes as a tenant selling both ways would save them.</summary>
    private static PayFlexPrefixes Prefixes(string? online = null, string? counter = null, string? eInvoice = null) =>
        new(online ?? EArchivePrefix, counter, eInvoice ?? EInvoicePrefix);

    private static readonly string SenderAlias =
        System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_SENDER_ALIAS") ?? "defaultgb";

    /// <summary>The sender unit of the test institution's e-Arşiv invoices — what its own e-Arşiv invoices carry.</summary>
    private static readonly string EArchiveSenderAlias =
        System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_EARCHIVE_SENDER_ALIAS") ?? "earchive";

    private static readonly string SellerTaxNumber =
        System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_SELLER_VKN") ?? "1234567890";

    [RequiresPayFlexTestFact]
    public async Task TheAccountAndItsPrefixes_CheckOut()
    {
        var verified = await Client()
            .VerifyAsync(Credentials!, Prefixes(counter: CounterEArchivePrefix), CancellationToken.None);

        output.WriteLine($"verify: {(verified.IsSuccess ? "ok" : verified.Error.Code)}");
        Assert.True(verified.IsSuccess);
    }

    [RequiresPayFlexTestFact]
    public async Task ATenantThatOnlySellsOverTheCounter_NeedsNoInternetPrefix()
    {
        var verified = await Client()
            .VerifyAsync(
                Credentials!,
                new PayFlexPrefixes(null, CounterEArchivePrefix, EInvoicePrefix),
                CancellationToken.None
            );

        output.WriteLine($"counter only: {(verified.IsSuccess ? "ok" : verified.Error.Code)}");
        Assert.True(verified.IsSuccess);
    }

    [RequiresPayFlexTestFact]
    public async Task AnInternetSalePrefix_IsNoUseAtTheCounter()
    {
        var verified = await Client()
            .VerifyAsync(Credentials!, Prefixes(counter: EArchivePrefix), CancellationToken.None);

        output.WriteLine($"internet prefix at the counter: {verified.Error.Code}");
        Assert.Equal("Invoicing.PayFlex.PrefixNotForCounterSales", verified.Error.Code);
    }

    [RequiresPayFlexTestFact]
    public async Task AWrongPassword_IsTheAccountsFault()
    {
        var wrong = Credentials! with { Password = "not-the-password" };

        var verified = await Client().VerifyAsync(wrong, Prefixes(), CancellationToken.None);

        output.WriteLine($"wrong password: {verified.Error.Code}");
        Assert.Equal(InvoicingErrors.PayFlexInvalidCredentials, verified.Error);
    }

    [RequiresPayFlexTestFact]
    public async Task APrefixTheInstitutionLacks_IsNamed()
    {
        var verified = await Client().VerifyAsync(Credentials!, Prefixes(online: "QQZ"), CancellationToken.None);

        output.WriteLine($"unknown prefix: {verified.Error.Code} {string.Join(",", verified.Error.MessageArgs ?? [])}");
        Assert.Equal("Invoicing.PayFlex.UnknownPrefix", verified.Error.Code);
    }

    [RequiresPayFlexTestFact]
    public async Task ANormalSalePrefix_IsNoUseForOnlineOrders()
    {
        var verified = await Client()
            .VerifyAsync(Credentials!, Prefixes(online: CounterEArchivePrefix), CancellationToken.None);

        output.WriteLine($"normal-sale prefix: {verified.Error.Code}");
        Assert.Equal("Invoicing.PayFlex.PrefixNotForInternetSales", verified.Error.Code);
    }

    [RequiresPayFlexTestFact]
    public async Task AnEArchivePrefix_IsNoEInvoicePrefix()
    {
        var verified = await Client()
            .VerifyAsync(Credentials!, Prefixes(eInvoice: EArchivePrefix), CancellationToken.None);

        Assert.Equal("Invoicing.PayFlex.PrefixNotEInvoice", verified.Error.Code);
    }

    [RequiresPayFlexTestFact]
    public async Task AnExemptEArchiveOrderInvoice_IsTaken_Asked_AndDownloaded()
    {
        var client = Client();
        var order = Order(id: $"test-{Guid.NewGuid():N}");
        var settings = Settings();
        settings.UpdateRule(
            20m,
            TaxSchemes.DefaultOnlineItemName,
            Seller with
            {
                TaxNumber = SellerTaxNumber,
            },
            Carrier
        );
        var draft = OrderInvoiceDraft.Prepare(settings, order).Value;
        var claimed = Invoice.Claim(
            InvoiceSource.Order(1, MarketplaceChannel.Ikas, order.Id, order.OrderNumber),
            InvoicingMode.PayFlexTest,
            new InvoiceAttempt(
                InvoiceKind.EArchive,
                draft.Buyer.IsCompany,
                InvoiceOrigin.Manual,
                draft.Plan,
                settings.Seller,
                settings.Carrier,
                Credentials!.InstitutionId,
                DateTimeOffset.UtcNow
            )
        );
        var account = new PayFlexAccount(
            PayFlexEnvironment.Test,
            Credentials.InstitutionId,
            Credentials.Username,
            EArchivePrefix,
            null,
            EInvoicePrefix,
            SenderAlias,
            EArchiveSenderAlias
        );
        var invoice = PayFlexInvoiceComposer.Compose(claimed, draft.Invoice, account, null, DateTimeOffset.UtcNow);

        var sent = await client.SendAsync(Credentials, invoice, CancellationToken.None);
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Code : null);
        output.WriteLine(
            $"send: {sent.Value.Outcome} code={sent.Value.Code} number={sent.Value.InvoiceNumber} ref={sent.Value.ReferenceNumber} url={sent.Value.ViewUrl} reason={sent.Value.Reason}"
        );
        Assert.Equal(PayFlexOutcome.Accepted, sent.Value.Outcome);

        var asked = await client.InquireAsync(Credentials, invoice.TrackNumber, CancellationToken.None);
        Assert.True(asked.IsSuccess, asked.IsFailure ? asked.Error.Code : null);
        output.WriteLine(
            $"inquiry: {asked.Value.Outcome} code={asked.Value.Code} number={asked.Value.InvoiceNumber} url={asked.Value.ViewUrl} reason={asked.Value.Reason}"
        );
        Assert.NotEqual(PayFlexOutcome.NotFound, asked.Value.Outcome);
        Assert.NotEqual(PayFlexOutcome.Refused, asked.Value.Outcome);

        var pdf = await client.DownloadPdfAsync(Credentials, invoice.TrackNumber, CancellationToken.None);
        output.WriteLine($"download: {(pdf.IsSuccess ? $"{pdf.Value.Length} bytes" : pdf.Error.Code)}");
        Assert.True(pdf.IsSuccess);
        if (System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_PDF_OUT") is { Length: > 0 } path)
            await File.WriteAllBytesAsync(path, pdf.Value);
    }

    // ── A fiş rung up at the counter ─────────────────────────────────────────────────────────────────────────────
    //
    // What the vendor document leaves open for a counter sale, asked of PayFlex itself. Each sends one test invoice
    // numbered from the normal-sale prefix: no internet-sale block, no order reference, no carrier. What PayFlex
    // answers decides what a tenant may do outside the demo — see docs/marketplace/PAYFLEX-EINVOICE-NOTES.md.

    /// <summary>Runs only when the PayFlex test account is in the environment — once per case.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    private sealed class RequiresPayFlexTestTheoryAttribute : TheoryAttribute
    {
        public override string? Skip
        {
            get => Credentials is null ? "PayFlex test account not in the environment" : base.Skip;
            set => base.Skip = value;
        }
    }

    /// <summary>The stand-in a test invoice is issued to: nobody's identity, an address that is no one's.</summary>
    private static readonly InvoiceBuyer CounterBuyer = new(
        InvoiceBuyer.UnidentifiedPerson,
        Title: null,
        "TEST",
        "ALICI",
        TaxOffice: null,
        "-",
        "-",
        "İstanbul",
        "Türkiye",
        Email: null,
        Phone: null
    );

    /// <summary>Sends a counter sale's e-Arşiv invoice taxed by <paramref name="plan"/>, as the issuer would compose it.</summary>
    private async Task<PayFlexAnswer> SendCounterSaleAsync(InvoicePlan plan, string what)
    {
        var now = DateTimeOffset.UtcNow;
        var draft = new InvoiceDraft(plan, CounterBuyer, SoldAt: now.AddMinutes(-5), Payment: null);
        var claimed = Invoice.Claim(
            InvoiceSource.Sale(1, saleDocumentId: 1, $"T-{now:yyyyMMddHHmmss}"),
            InvoicingMode.PayFlexTest,
            new InvoiceAttempt(
                InvoiceKind.EArchive,
                BuyerIsCompany: false,
                InvoiceOrigin.Manual,
                plan,
                // A counter-only tenant: no site to name, nothing shipped.
                Seller with
                {
                    TaxNumber = SellerTaxNumber,
                    WebAddress = "",
                },
                new ShippingCarrier(),
                Credentials!.InstitutionId,
                now
            )
        );
        var account = new PayFlexAccount(
            PayFlexEnvironment.Test,
            Credentials.InstitutionId,
            Credentials.Username,
            OnlineEArchivePrefix: null,
            CounterEArchivePrefix,
            EInvoicePrefix,
            SenderAlias,
            EArchiveSenderAlias
        );
        var invoice = PayFlexInvoiceComposer.Compose(claimed, draft, account, null, now);

        var sent = await Client().SendAsync(Credentials, invoice, CancellationToken.None);
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Code : null);
        output.WriteLine(
            $"{what}: {sent.Value.Outcome} code={sent.Value.Code} number={sent.Value.InvoiceNumber} url={sent.Value.ViewUrl} reason={sent.Value.Reason}"
        );
        return sent.Value;
    }

    private static readonly InvoicedItem[] ABracelet = [new InvoicedItem { Name = "22 Ayar Bilezik", Quantity = 1m }];

    [RequiresPayFlexTestFact]
    public async Task ACounterSalesEArchive_OfGold_IsTaken_FromTheNormalSalePrefix()
    {
        var plan = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, 20m, ABracelet).Value;

        var answer = await SendCounterSaleAsync(plan, "counter e-Arşiv, gold 805");

        // Refused: a fiş is invoiced in the demo only, and Innova is asked what a counter sale's invoice needs.
        Assert.Equal(PayFlexOutcome.Accepted, answer.Outcome);
        Assert.StartsWith(CounterEArchivePrefix, answer.InvoiceNumber);
    }

    [RequiresPayFlexTestFact]
    public async Task AStandardInvoice_OfAFixedPriceFis_IsTaken_WithALinePerItem()
    {
        // A watch and two straps, each a piece and a line of its own: three lines at 20%, and one tax subtotal for the
        // rate — not one per line.
        var plan = StandardPlan
            .Create(
                "TRY",
                20m,
                [
                    new InvoicedItem
                    {
                        Name = "Kol Saati",
                        Quantity = 1m,
                        Total = 12_000m,
                    },
                    new InvoicedItem
                    {
                        Name = "Saat Kordonu",
                        Quantity = 1m,
                        Total = 750m,
                    },
                    new InvoicedItem
                    {
                        Name = "Saat Kordonu",
                        Quantity = 1m,
                        Total = 750m,
                    },
                ]
            )
            .Value;

        var answer = await SendCounterSaleAsync(plan, "counter e-Arşiv, standard");

        // Refused: the VAT is figured on the invoice's total and spread by largest remainder; at the last, one line.
        Assert.Equal(PayFlexOutcome.Accepted, answer.Outcome);
    }

    [RequiresPayFlexTestFact]
    public async Task ASilverFis_IsTaken_UnderCode808()
    {
        var plan = SpecialBasePlan
            .Create(
                TaxScheme.SilverSpecialBase,
                4_000m,
                "TRY",
                20m,
                20m,
                [new InvoicedItem { Name = "925 Ayar Gümüş Kolye", Quantity = 1m }]
            )
            .Value;

        var answer = await SendCounterSaleAsync(plan, "counter e-Arşiv, silver 808");

        // Refused: a silver fiş is refused outside the demo with PayFlex's own reason; the demo still invoices it.
        Assert.Equal(PayFlexOutcome.Accepted, answer.Outcome);
    }

    [RequiresPayFlexTestTheory]
    [InlineData(1)]
    [InlineData(10)]
    public async Task ASpecialBaseInvoice_IsTaken_AtARateOtherThanTwenty(int vatPercent)
    {
        var plan = SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, vatPercent, ABracelet).Value;

        var answer = await SendCounterSaleAsync(plan, $"counter e-Arşiv, gold 805 at {vatPercent}%");

        // Refused: the rate of a special-base fiş is held at 20 — the dialog offers no other.
        Assert.Equal(PayFlexOutcome.Accepted, answer.Outcome);
    }

    [RequiresPayFlexTestFact]
    public async Task ACompanysTaxNumber_IsLookedUpForAnEInvoiceMailbox()
    {
        var mailbox = await Client().FindEInvoiceMailboxAsync(Credentials!, SellerTaxNumber, CancellationToken.None);

        output.WriteLine(
            $"mailbox for the seller's own VKN: {(mailbox.IsSuccess ? mailbox.Value ?? "none" : mailbox.Error.Code)}"
        );
        Assert.True(mailbox.IsSuccess);
    }
}

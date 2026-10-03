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
        new(new PayFlexChannels(Microsoft.Extensions.Options.Options.Create(new InvoicingOptions())), new OutputLogger(output));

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
    private static readonly string EArchivePrefix = System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_EARCHIVE_PREFIX") ?? "ARI";

    /// <summary>An e-Arşiv prefix for normal sales — what a fiş rung up at the counter is numbered from. In the test institution, KGA.</summary>
    private static readonly string CounterEArchivePrefix = System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_COUNTER_EARCHIVE_PREFIX") ?? "KGA";

    private static readonly string EInvoicePrefix = System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_EINVOICE_PREFIX") ?? "KGF";

    /// <summary>The account's prefixes as a shop selling both ways would save them.</summary>
    private static PayFlexPrefixes Prefixes(string? online = null, string? counter = null, string? eInvoice = null) =>
        new(online ?? EArchivePrefix, counter, eInvoice ?? EInvoicePrefix);

    private static readonly string SenderAlias = System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_SENDER_ALIAS") ?? "defaultgb";

    private static readonly string SellerTaxNumber = System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_SELLER_VKN") ?? "1234567890";

    [RequiresPayFlexTestFact]
    public async Task TheAccountAndItsPrefixes_CheckOut()
    {
        var verified = await Client().VerifyAsync(Credentials!, Prefixes(counter: CounterEArchivePrefix), CancellationToken.None);

        output.WriteLine($"verify: {(verified.IsSuccess ? "ok" : verified.Error.Code)}");
        Assert.True(verified.IsSuccess);
    }

    [RequiresPayFlexTestFact]
    public async Task AShopThatOnlySellsOverTheCounter_NeedsNoInternetPrefix()
    {
        var verified = await Client().VerifyAsync(Credentials!, new PayFlexPrefixes(null, CounterEArchivePrefix, EInvoicePrefix), CancellationToken.None);

        output.WriteLine($"counter only: {(verified.IsSuccess ? "ok" : verified.Error.Code)}");
        Assert.True(verified.IsSuccess);
    }

    [RequiresPayFlexTestFact]
    public async Task AnInternetSalePrefix_IsNoUseAtTheCounter()
    {
        var verified = await Client().VerifyAsync(Credentials!, Prefixes(counter: EArchivePrefix), CancellationToken.None);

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
        var verified = await Client().VerifyAsync(Credentials!, Prefixes(online: CounterEArchivePrefix), CancellationToken.None);

        output.WriteLine($"normal-sale prefix: {verified.Error.Code}");
        Assert.Equal("Invoicing.PayFlex.PrefixNotForInternetSales", verified.Error.Code);
    }

    [RequiresPayFlexTestFact]
    public async Task AnEArchivePrefix_IsNoEInvoicePrefix()
    {
        var verified = await Client().VerifyAsync(Credentials!, Prefixes(eInvoice: EArchivePrefix), CancellationToken.None);

        Assert.Equal("Invoicing.PayFlex.PrefixNotEInvoice", verified.Error.Code);
    }

    [RequiresPayFlexTestFact]
    public async Task ASpecialBaseEArchiveInvoice_IsTaken_Asked_AndDownloaded()
    {
        var client = Client();
        var order = Order(id: $"test-{Guid.NewGuid():N}");
        var settings = Settings();
        settings.UpdateRule(20m, Seller with { TaxNumber = SellerTaxNumber }, Carrier);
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
        var account = new PayFlexAccount(PayFlexEnvironment.Test, Credentials.InstitutionId, Credentials.Username, EArchivePrefix, null, EInvoicePrefix, SenderAlias);
        var invoice = PayFlexInvoiceComposer.Compose(claimed, draft.Invoice, account, null, DateTimeOffset.UtcNow);

        var sent = await client.SendAsync(Credentials, invoice, CancellationToken.None);
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Code : null);
        output.WriteLine($"send: {sent.Value.Outcome} code={sent.Value.Code} number={sent.Value.InvoiceNumber} ref={sent.Value.ReferenceNumber} url={sent.Value.ViewUrl} reason={sent.Value.Reason}");
        Assert.Equal(PayFlexOutcome.Accepted, sent.Value.Outcome);

        var asked = await client.InquireAsync(Credentials, invoice.TrackNumber, CancellationToken.None);
        Assert.True(asked.IsSuccess, asked.IsFailure ? asked.Error.Code : null);
        output.WriteLine($"inquiry: {asked.Value.Outcome} code={asked.Value.Code} number={asked.Value.InvoiceNumber} url={asked.Value.ViewUrl} reason={asked.Value.Reason}");
        Assert.NotEqual(PayFlexOutcome.NotFound, asked.Value.Outcome);
        Assert.NotEqual(PayFlexOutcome.Refused, asked.Value.Outcome);

        var pdf = await client.DownloadPdfAsync(Credentials, invoice.TrackNumber, CancellationToken.None);
        output.WriteLine($"download: {(pdf.IsSuccess ? $"{pdf.Value.Length} bytes" : pdf.Error.Code)}");
        Assert.True(pdf.IsSuccess);
        if (System.Environment.GetEnvironmentVariable("PAYFLEX_TEST_PDF_OUT") is { Length: > 0 } path)
            await File.WriteAllBytesAsync(path, pdf.Value);
    }

    [RequiresPayFlexTestFact]
    public async Task ACompanysTaxNumber_IsLookedUpForAnEInvoiceMailbox()
    {
        var mailbox = await Client().FindEInvoiceMailboxAsync(Credentials!, SellerTaxNumber, CancellationToken.None);

        output.WriteLine($"mailbox for the seller's own VKN: {(mailbox.IsSuccess ? mailbox.Value ?? "none" : mailbox.Error.Code)}");
        Assert.True(mailbox.IsSuccess);
    }
}

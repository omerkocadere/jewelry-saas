using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Application.Marketplace.Invoicing.Closures;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.DeferOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.GetClosedOrderInvoices;
using KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;
using KuyumSmart.Application.Marketplace.Invoicing.HandleOrderClosure;
using KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;
using KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoiceFile;
using KuyumSmart.Application.Marketplace.Invoicing.RefreshOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.UndoInvoicedElsewhere;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Services.Invoicing;
using KuyumSmart.Infrastructure.Services.Security;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Issuing an order's invoice against a real database: the claim that stops a second invoice, the live lock, an
/// unanswered send that is asked about rather than sent again, and what is written to ikas — only ever a live invoice.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderInvoiceRequestTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>The fişler this test rang up, to be taken back out with their invoices when it ends.</summary>
    private readonly List<int> _fisler = [];

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>
    /// A fiş and its invoice go with the test that made them: the neighbours on this server clear every tenant's
    /// drawers, and a drawer cannot go while a fiş rung on it stays.
    /// </summary>
    public Task DisposeAsync() => FisSeed.RemoveAsync(fixture, _fisler);

    private static readonly AesGcmSecretProtector Protector = TestSecretProtector.Instance;

    /// <summary>ikas, as far as invoicing can tell: the orders it is given, what was recorded on them, and what the run asked.</summary>
    private sealed class FakeIkas(params IkasInvoiceSource[] orders) : IIkasClient
    {
        public List<IkasOrderInvoiceRecord> Recorded { get; } = [];

        /// <summary>Every "paid and changed since" the automatic run asked.</summary>
        public List<DateTimeOffset> AskedSince { get; } = [];

        /// <summary>Set to make every read fail with it — ikas down, or the tenant's app revoked.</summary>
        public Error? Failing { get; set; }

        /// <summary>What "changed since" answers — each order as ikas shows it now, cancelled or refunded lines and all.</summary>
        public List<IkasOrderClosureSnapshot> Changed { get; } = [];

        /// <summary>Every "changed since" the closure check asked.</summary>
        public List<DateTimeOffset> AskedChangedSince { get; } = [];

        /// <summary>Set to make the closure check's read alone fail with it, every other read answering as usual.</summary>
        public Error? ChangedFailing { get; set; }

        /// <summary>Runs as an order is read — what the owner does while a turn is under way.</summary>
        public Func<string, Task>? OnRead { get; set; }

        public async Task<Result<IkasInvoiceSource>> GetInvoiceSourceAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        )
        {
            if (OnRead is { } onRead)
                await onRead(orderId);

            if (Failing is { } failing)
                return Result.Failure<IkasInvoiceSource>(failing);

            return orders.FirstOrDefault(o => o.Id == orderId) is { } order
                ? Result.Success(order)
                : Result.Failure<IkasInvoiceSource>(MarketplaceErrors.OrderNotFound);
        }

        /// <summary>Set to make every write of an invoice fail with it — the tenant's app not allowed to change orders.</summary>
        public Error? RecordFailing { get; set; }

        /// <summary>Every write of an invoice tried, taken or not.</summary>
        public int RecordAttempts { get; set; }

        public Task<Result> AddOrderInvoiceAsync(
            IkasCredentials credentials,
            IkasOrderInvoiceRecord invoice,
            CancellationToken cancellationToken
        )
        {
            RecordAttempts++;
            if (RecordFailing is { } failing)
                return Task.FromResult(Result.Failure(failing));

            Recorded.Add(invoice);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<IReadOnlyList<IkasOrderChange>>> ListPaidOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        )
        {
            AskedSince.Add(since);
            return Task.FromResult(
                Failing is { } failing
                    ? Result.Failure<IReadOnlyList<IkasOrderChange>>(failing)
                    : Result.Success<IReadOnlyList<IkasOrderChange>>([
                        .. orders
                            .Where(o => o.PaymentStatus is "PAID" or "OVER_PAID" or "PARTIALLY_PAID")
                            .Select(Change),
                    ])
            );
        }

        public Task<Result<IReadOnlyList<IkasOrderClosureSnapshot>>> ListOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        )
        {
            AskedChangedSince.Add(since);
            return Task.FromResult(
                (ChangedFailing ?? Failing) is { } failing
                    ? Result.Failure<IReadOnlyList<IkasOrderClosureSnapshot>>(failing)
                    : Result.Success<IReadOnlyList<IkasOrderClosureSnapshot>>([.. Changed])
            );
        }

        public Task<Result<IkasOrderList>> ListOrdersAsync(
            IkasCredentials credentials,
            IkasOrderSearch search,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Result.Success(
                    new IkasOrderList([.. orders.Select(Row)], orders.Length, search.Page, search.PageSize, null)
                )
            );

        /// <summary>The order with the invoices recorded on it — what the live write-back asks before writing.</summary>
        public Task<Result<IkasOrderDetailDto>> GetOrderAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        )
        {
            var order = orders.Single(o => o.Id == orderId);
            return Task.FromResult(
                Result.Success(
                    new IkasOrderDetailDto(
                        order.Id,
                        order.OrderNumber,
                        order.OrderedAt,
                        order.CancelledAt,
                        order.Status,
                        order.PaymentStatus,
                        order.PackageStatus,
                        order.TotalFinalPrice,
                        order.TotalFinalPrice,
                        order.CurrencyCode,
                        null,
                        null,
                        order.Customer,
                        order.BillingAddress,
                        order.ShippingAddress,
                        [],
                        [],
                        [],
                        [],
                        order.Payments,
                        [
                            .. Recorded
                                .Where(r => r.OrderId == orderId)
                                .Select(r => new IkasInvoiceDto(
                                    r.InvoiceNumber,
                                    r.InvoiceNumber,
                                    "INDIVIDUAL",
                                    null,
                                    true,
                                    "KuyumSmart"
                                )),
                        ]
                    )
                )
            );
        }

        public Task<Result> VerifyCredentialsAsync(
            string clientId,
            string clientSecret,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasOrderCountsDto>> CountOrdersAsync(
            IkasCredentials credentials,
            IkasOrderCountSearch search,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(
            IkasCredentials credentials,
            string orderId,
            string invoiceId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        private static IkasOrderChange Change(IkasInvoiceSource o) =>
            new(
                o.Id,
                o.OrderedAt,
                o.Status,
                o.PaymentStatus,
                o.PackageStatus,
                o.CancelledAt,
                [.. o.Lines.Select(l => new IkasLineState(l.Status, l.Quantity))],
                o.InvoiceCount
            );

        private static IkasOrderListItemDto Row(IkasInvoiceSource o) =>
            new(
                o.Id,
                o.OrderNumber,
                o.OrderedAt,
                o.Status,
                o.PaymentStatus,
                null,
                o.PackageStatus,
                o.TotalFinalPrice,
                o.CurrencyCode,
                "Ayşe Yılmaz",
                false,
                o.InvoiceCount,
                null,
                null
            );
    }

    /// <summary>A tenant with ikas connected and invoicing set up in <paramref name="mode"/> — a PayFlex mode with its account.</summary>
    private async Task<FakeCurrentUser> InvoicingTenantAsync(
        InvoicingMode mode = InvoicingMode.Simulation,
        Action<InvoicingSettings>? also = null,
        FakeCurrentUser? on = null
    )
    {
        var admin = on ?? FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(admin);

        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                Protector.Protect(
                    "s_secret",
                    MarketplaceConnection.SecretPurpose(admin.TenantId!.Value, MarketplaceChannel.Ikas)
                ),
                Now
            )
        );

        var settings = Settings();
        if (InvoicingSettings.EnvironmentOf(mode) is { } environment)
        {
            settings.SetPayFlexAccount(
                Account(environment),
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(admin.TenantId.Value)),
                Now
            );
            Assert.True(settings.ChangeMode(mode).IsSuccess);
        }

        also?.Invoke(settings);
        db.InvoicingSettings.Add(settings);
        await db.SaveChangesAsync();
        return admin;
    }

    private static Microsoft.Extensions.Options.IOptions<InvoicingOptions> Server(bool allowLive) =>
        Microsoft.Extensions.Options.Options.Create(new InvoicingOptions { AllowLive = allowLive });

    /// <summary>The tenant's settings as the app wires them: read, checked against the server's switch, their password opened.</summary>
    private static InvoicingSettingsService SettingsOf(ApplicationDbContext db, bool allowLive = false) =>
        new(db, Protector, Server(allowLive), new FixedTimeProvider(Now));

    /// <summary>The issuer as the app wires it: an order's live invoice is written back to ikas through the recorder.</summary>
    private static InvoiceIssuer Issuer(
        ApplicationDbContext db,
        IPayFlexClient payFlex,
        IIkasClient ikas,
        bool allowLive = false,
        DateTimeOffset? at = null,
        IDemoInvoiceRenderer? renderer = null
    )
    {
        var settings = SettingsOf(db, allowLive);
        var time = new FixedTimeProvider(at ?? Now);
        var recorder = new IkasInvoiceRecorder(
            db,
            payFlex,
            ikas,
            new IkasCredentialsReader(db, Protector),
            settings,
            time,
            NullLogger<IkasInvoiceRecorder>.Instance
        );

        return new InvoiceIssuer(
            db,
            settings,
            payFlex,
            renderer ?? new RecordingRenderer(),
            recorder,
            new SqlInvoiceLock(db),
            Server(allowLive),
            time,
            NullLogger<InvoiceIssuer>.Instance
        );
    }

    /// <summary>The ikas side of it: the order read from the tenant's store, figured, and handed to <paramref name="issuer"/>.</summary>
    private static OrderInvoiceIssuer Orders(InvoiceIssuer issuer, ApplicationDbContext db, IIkasClient ikas) =>
        new(issuer, ikas, new IkasCredentialsReader(db, Protector), db);

    /// <summary>The owner's button, confirmed in the tenant's mode as the drawer showed it — or in <paramref name="confirmed"/>.</summary>
    private static async Task<Result<InvoiceStateDto>> IssueAsync(
        ApplicationDbContext db,
        FakeCurrentUser admin,
        IIkasClient ikas,
        IPayFlexClient? payFlex = null,
        bool allowLive = false,
        string orderId = "o-1",
        InvoicingMode? confirmed = null
    )
    {
        var mode = confirmed ?? (await db.InvoicingSettings.AsNoTracking().SingleAsync()).Mode;
        var issuer = Issuer(db, payFlex ?? new FakePayFlex(), ikas, allowLive);
        return await new IssueOrderInvoiceCommandHandler(
            SettingsOf(db, allowLive),
            Orders(issuer, db, ikas),
            admin
        ).Handle(new IssueOrderInvoiceCommand(orderId, mode), CancellationToken.None);
    }

    private static Task<Result<InvoiceStateDto>> RefreshAsync(
        ApplicationDbContext db,
        FakeCurrentUser admin,
        IIkasClient ikas,
        IPayFlexClient payFlex,
        DateTimeOffset? at = null,
        bool allowLive = false
    )
    {
        var issuer = Issuer(db, payFlex, ikas, allowLive, at);
        return new RefreshOrderInvoiceCommandHandler(
            issuer,
            SettingsOf(db, allowLive),
            Orders(issuer, db, ikas),
            admin
        ).Handle(new RefreshOrderInvoiceCommand("o-1"), CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task TheDemo_IssuesAtOnce_UnderANumberGibNeverIssues_AndASecondTapIsRefused()
    {
        var admin = await InvoicingTenantAsync();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
        {
            var issued = (await IssueAsync(db, admin, ikas)).Value;

            Assert.Equal(InvoiceStatus.Issued, issued.Status);
            Assert.Equal(InvoicingMode.Simulation, issued.Mode);
            Assert.StartsWith("DEMO-2026-", issued.InvoiceNumber);
            Assert.Equal(333.33m, issued.Figures.Vat);
            Assert.Equal([8_000m, 1_666.67m], issued.Figures.Lines.Select(l => l.Amount));
        }

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueAsync(db, admin, ikas)).Error);

        await using var check = fixture.CreateContext(admin);
        var row = await check.Invoices.SingleAsync();
        Assert.Equal(InvoiceOrigin.Manual, row.Origin);
        Assert.Equal(TaxSchemes.DefaultOnlineItemName, Assert.Single(row.Items).Name);
        Assert.Equal([InvoiceLineKind.Gold, InvoiceLineKind.Labor], row.Plan.Lines.Select(l => l.Kind));
        Assert.Equal(Seller.Title, row.Seller.Title);
        Assert.Empty(ikas.Recorded);
    }

    /// <summary>Plays the other tab: claims the same order in the instant between this request's look and its claim.</summary>
    private sealed class OtherTabClaimsFirst(SqlServerFixture fixture, FakeCurrentUser admin) : SaveChangesInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_done)
            {
                _done = true;
                await using var other = fixture.CreateContext(admin);
                var draft = OrderInvoiceDraft.Prepare(Settings(), Order()).Value;
                other.Invoices.Add(
                    Invoice.Claim(
                        InvoiceSource.Order(admin.TenantId!.Value, MarketplaceChannel.Ikas, "o-1", "1001"),
                        InvoicingMode.Simulation,
                        new InvoiceAttempt(
                            InvoiceKind.EArchive,
                            false,
                            InvoiceOrigin.Automatic,
                            draft.Plan,
                            Seller,
                            Carrier,
                            null,
                            Now
                        )
                    )
                );
                await other.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }

    [RequiresDockerFact]
    public async Task TwoClaimsAtOnce_LeaveOneInvoice_AndTellTheSecondItIsUnderWay()
    {
        var admin = await InvoicingTenantAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(
                new TenantEntityInterceptor(TestDataScope.Of(admin)),
                new OtherTabClaimsFirst(fixture, admin)
            )
            .Options;
        await using (var db = new ApplicationDbContext(options, TestDataScope.Of(admin)))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, new FakeIkas(Order()))).Error);

        await using var check = fixture.CreateContext(admin);
        Assert.Equal(InvoiceOrigin.Automatic, (await check.Invoices.SingleAsync()).Origin);
    }

    [RequiresDockerFact]
    public async Task ALiveTenant_OnAServerThatIssuesNoLiveInvoices_IssuesNothing_AndWritesNothingToIkas()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoicingErrors.LiveLocked,
                (await IssueAsync(db, admin, ikas, payFlex, allowLive: false)).Error
            );

        Assert.Empty(payFlex.Sent);
        Assert.Empty(ikas.Recorded);
        await using var check = fixture.CreateContext(admin);
        Assert.False(await check.Invoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task ASendWithNoAnswer_StaysPending_AndIsAskedAbout_NeverSentAgain()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.PayFlexUnavailable, (await IssueAsync(db, admin, ikas, payFlex)).Error);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        Assert.Single(payFlex.Sent);
        await using var check = fixture.CreateContext(admin);
        Assert.Equal(InvoiceStatus.Pending, (await check.Invoices.SingleAsync()).Status);
    }

    [RequiresDockerFact]
    public async Task ARefusal_IsKeptWithoutIdentityNumbers_AndTheOrderIsTriedAgainUnderANewTrackNumber()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "0002", Reason: "Alıcı 12345678901 eksik"),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
        {
            var refused = await IssueAsync(db, admin, ikas, payFlex);
            Assert.Equal("Invoicing.PayFlex.Rejected", refused.Error.Code);
        }

        Guid firstTrack;
        await using (var db = fixture.CreateContext(admin))
        {
            var failed = await db.Invoices.SingleAsync();
            Assert.Equal(InvoiceStatus.Failed, failed.Status);
            Assert.Equal("Alıcı *** eksik", failed.ErrorMessage);
            firstTrack = failed.TrackNumber;
        }

        payFlex.SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000002", 43);
        await using (var db = fixture.CreateContext(admin))
        {
            var retried = (await IssueAsync(db, admin, ikas, payFlex)).Value;
            Assert.Equal(InvoiceStatus.Sent, retried.Status);
            Assert.Equal(2, retried.Attempt);
        }

        Assert.Equal(2, payFlex.Sent.Count);
        Assert.NotEqual(firstTrack, payFlex.Sent[1].TrackNumber);
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, payFlex.Sent[1].Buyer.IdentityNumber);
    }

    [RequiresDockerFact]
    public async Task ADeliveredTestInvoice_IsNeverRecordedInIkas()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA1", 1, "https://view/1"),
        };
        var ikas = new FakeIkas(Order());

        await using var db = fixture.CreateContext(admin);
        Assert.Equal(InvoiceStatus.Issued, (await IssueAsync(db, admin, ikas, payFlex, allowLive: true)).Value.Status);

        Assert.Empty(ikas.Recorded);
    }

    [RequiresDockerFact]
    public async Task ADeliveredLiveInvoice_IsRecordedOnItsOrderInIkas_WithItsPdf()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000009", 9, "https://view/9"),
            InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000009", ViewUrl: "https://view/9"),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoiceStatus.Sent,
                (await IssueAsync(db, admin, ikas, payFlex, allowLive: true)).Value.Status
            );
        Assert.Empty(ikas.Recorded);

        // Delivered, asked about later: then, and only then, it goes to ikas.
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoiceStatus.Issued,
                (await RefreshAsync(db, admin, ikas, payFlex, allowLive: true)).Value.Status
            );

        var recorded = Assert.Single(ikas.Recorded);
        Assert.Equal(
            ("o-1", "KGA2026000000009", false),
            (recorded.OrderId, recorded.InvoiceNumber, recorded.IsCompany)
        );
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(recorded.Pdf));
        await using var check = fixture.CreateContext(admin);
        Assert.NotNull((await check.Invoices.SingleAsync()).ChannelRecordedAt);
    }

    [RequiresDockerFact]
    public async Task APersonRegisteredForEInvoice_IsBilledAnEInvoice_ForTheirOnlineOrderToo()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex { Mailboxes = { ["12345678901"] = "urn:mail:defaultpk@yilmaz.com" } };
        var ikas = new FakeIkas(Order());

        await using var db = fixture.CreateContext(admin);
        var issued = await IssueAsync(db, admin, ikas, payFlex, allowLive: true);

        Assert.Equal(["12345678901"], payFlex.MailboxesAsked);
        Assert.Equal(InvoiceKind.EInvoice, issued.Value.Kind);
        var sent = Assert.Single(payFlex.Sent);
        Assert.Equal(("KGF", "urn:mail:defaultpk@yilmaz.com"), (sent.Prefix, sent.ReceiverAlias));
        // The internet-sale block is the e-Arşiv's: PayFlex marks the sale type "−" for an e-Fatura, a company's or a person's.
        Assert.Null(sent.OnlineSale);
    }

    [RequiresDockerFact]
    public async Task APayFlexThatCannotSayWhetherTheBuyerIsRegistered_IssuesNothing()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex { MailboxFailure = InvoicingErrors.PayFlexUnavailable };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoicingErrors.PayFlexUnavailable,
                (await IssueAsync(db, admin, ikas, payFlex, allowLive: true)).Error
            );

        // Not "no": an e-Arşiv to a buyer who may be registered is a wrong legal document, so nothing is claimed or sent.
        Assert.Empty(payFlex.Sent);
        await using var check = fixture.CreateContext(admin);
        Assert.Empty(await check.Invoices.ToListAsync());
    }

    /// <summary>The owner's "Faturayı önizle": the PDF the order's invoice would be, at <paramref name="laborSharePercent"/>.</summary>
    private static Task<Result<InvoiceFile>> PreviewFileAsync(
        ApplicationDbContext db,
        FakeCurrentUser admin,
        IIkasClient ikas,
        IPayFlexClient payFlex,
        bool allowLive = false,
        decimal? laborSharePercent = null,
        IDemoInvoiceRenderer? renderer = null
    )
    {
        var issuer = Issuer(db, payFlex, ikas, allowLive, renderer: renderer);
        return new PreviewOrderInvoiceFileQueryHandler(
            SettingsOf(db, allowLive),
            Orders(issuer, db, ikas),
            admin
        ).Handle(new PreviewOrderInvoiceFileQuery("o-1", laborSharePercent), CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task APayFlexPreview_IsWhatTheIssueWouldSend_AndClaimsNothing()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
        {
            var file = (await PreviewFileAsync(db, admin, ikas, payFlex)).Value;
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(file.Content));
            Assert.EndsWith("-onizleme.pdf", file.FileName);
        }

        // Rendered, never sent, and nothing claimed: the order may be previewed again and issued as if it never was.
        var previewed = Assert.Single(payFlex.Previewed);
        Assert.Empty(payFlex.Sent);
        await using (var check = fixture.CreateContext(admin))
            Assert.False(await check.Invoices.AnyAsync());

        await using (var db = fixture.CreateContext(admin))
            Assert.True((await IssueAsync(db, admin, ikas, payFlex)).IsSuccess);

        // The same invoice the issue then sent — but its own attempt, under its own track number.
        var sent = Assert.Single(payFlex.Sent);
        Assert.Equal(
            (
                sent.Kind,
                sent.Prefix,
                sent.SenderAlias,
                sent.NumberOnInvoice,
                sent.Buyer,
                sent.Plan.Total,
                sent.Plan.Vat
            ),
            (
                previewed.Kind,
                previewed.Prefix,
                previewed.SenderAlias,
                previewed.NumberOnInvoice,
                previewed.Buyer,
                previewed.Plan.Total,
                previewed.Plan.Vat
            )
        );
        Assert.Equal(sent.Plan.Lines.Select(l => l.Amount), previewed.Plan.Lines.Select(l => l.Amount));
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, previewed.Buyer.IdentityNumber);
        Assert.NotEqual(sent.TrackNumber, previewed.TrackNumber);
    }

    [RequiresDockerFact]
    public async Task APreview_IsFiguredAtTheShareTheOwnerTyped()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using var db = fixture.CreateContext(admin);
        Assert.True((await PreviewFileAsync(db, admin, ikas, payFlex, laborSharePercent: 0m)).IsSuccess);

        // What a 0 share makes of the invoice is OrderInvoiceDraft's to say; here, only that the share reached it.
        Assert.DoesNotContain(InvoiceLineKind.Labor, Assert.Single(payFlex.Previewed).Plan.Lines.Select(l => l.Kind));
    }

    [RequiresDockerFact]
    public async Task TheDemoPreview_IsDrawnWithNoNumber_AndClaimsNothing()
    {
        var admin = await InvoicingTenantAsync();
        var renderer = new RecordingRenderer();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.True((await PreviewFileAsync(db, admin, ikas, new FakePayFlex(), renderer: renderer)).IsSuccess);

        var drawn = renderer.Drawn!;
        Assert.DoesNotContain("DEMO-", drawn.InvoiceNumber);
        Assert.Equal([8_000m, 1_666.67m], drawn.Plan.Lines.Select(l => l.Amount));
        await using var check = fixture.CreateContext(admin);
        Assert.False(await check.Invoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task APreviewPayFlexRefuses_SaysWhy_AndClaimsNothing()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            PreviewAnswer = Result.Failure<byte[]>(InvoicingErrors.PayFlexRejected("vergi muafiyeti girilmelidir")),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal("Invoicing.PayFlex.Rejected", (await PreviewFileAsync(db, admin, ikas, payFlex)).Error.Code);

        await using var check = fixture.CreateContext(admin);
        Assert.False(await check.Invoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task ALiveTenant_OnAServerThatIssuesNoLiveInvoices_PreviewsNothing()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using var db = fixture.CreateContext(admin);
        Assert.Equal(InvoicingErrors.LiveLocked, (await PreviewFileAsync(db, admin, ikas, payFlex)).Error);

        Assert.Empty(payFlex.Previewed);
    }

    [RequiresDockerFact]
    public async Task TheOrderList_ShowsTheTenantsInvoicesInItsCurrentModeOnly()
    {
        var admin = await InvoicingTenantAsync();
        await using (var db = fixture.CreateContext(admin))
            Assert.True((await IssueAsync(db, admin, new FakeIkas(Order()))).IsSuccess);

        await using (var db = fixture.CreateContext(admin))
        {
            var states = await new OrderInvoiceStates(db).ForOrdersAsync(
                admin.TenantId!.Value,
                ["o-1", "o-2"],
                CancellationToken.None
            );
            Assert.Equal(["o-1"], states.Keys);
        }

        // Moved on to PayFlex's test environment, the demo's invoice is no longer the order's invoice.
        await using (var db = fixture.CreateContext(admin))
        {
            var settings = await db.InvoicingSettings.SingleAsync();
            settings.SetPayFlexAccount(
                Account(),
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(admin.TenantId.Value)),
                Now
            );
            settings.ChangeMode(InvoicingMode.PayFlexTest);
            await db.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext(admin);
        Assert.Empty(
            await new OrderInvoiceStates(check).ForOrdersAsync(admin.TenantId.Value, ["o-1"], CancellationToken.None)
        );
    }

    [RequiresDockerFact]
    public async Task TheOrderList_ShowsARealInvoice_WhateverModeTheTenantHasMovedTo()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000009", 9, "https://view/9"),
        };
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoiceStatus.Issued,
                (await IssueAsync(db, admin, new FakeIkas(Order()), payFlex, allowLive: true)).Value.Status
            );

        // The owner leaves live — the account replaced, the demo tried out. What went to GİB is no less the order's invoice.
        await using (var db = fixture.CreateContext(admin))
        {
            (await db.InvoicingSettings.SingleAsync()).ChangeMode(InvoicingMode.Simulation);
            await db.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext(admin);
        var shown = Assert.Single(
            await new OrderInvoiceStates(check).ForOrdersAsync(admin.TenantId!.Value, ["o-1"], CancellationToken.None)
        );
        Assert.Equal(
            ("o-1", InvoicingMode.PayFlexLive, "KGA2026000000009"),
            (shown.Key, shown.Value.Mode, shown.Value.InvoiceNumber)
        );

        // And the order gets no demo invoice beside it.
        Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueAsync(check, admin, new FakeIkas(Order()))).Error);
        Assert.Equal(1, await check.Invoices.CountAsync());
    }

    /// <summary>
    /// The channel cancelling or refunding the whole order settles it: there is nothing left to invoice, so it leaves the
    /// list by itself. An order closed in part still has lines that stand, so it stays.
    /// </summary>
    [RequiresDockerFact]
    public async Task AFullyClosedOrder_LeavesKesilemeyenler_APartlyClosedOneStays()
    {
        var admin = await InvoicingTenantAsync();

        await using (var db = fixture.CreateContext(admin))
        {
            foreach (
                var (order, closure) in new[]
                {
                    ("o-cancelled", OrderClosure.Cancelled),
                    ("o-refunded", OrderClosure.Refunded),
                    ("o-partly", OrderClosure.PartiallyCancelled),
                    ("o-partly-refunded", OrderClosure.PartiallyRefunded),
                }
            )
            {
                var invoice = Invoice.Unissuable(
                    InvoiceSource.Order(admin.TenantId!.Value, MarketplaceChannel.Ikas, order, order),
                    InvoicingMode.Simulation,
                    InvoiceOrigin.Automatic,
                    InvoicingErrors.NothingToInvoice,
                    Now
                );
                invoice.RecordClosure(closure, Now);
                db.Invoices.Add(invoice);
            }

            await db.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext(admin);
        var listed = (
            await new GetUnresolvedOrderInvoicesQueryHandler(check, admin).Handle(
                new GetUnresolvedOrderInvoicesQuery(),
                CancellationToken.None
            )
        ).Value;

        // Each says why it is stuck: the part that stands needs an invoice from elsewhere.
        Assert.Equal(
            [("o-partly", OrderClosure.PartiallyCancelled), ("o-partly-refunded", OrderClosure.PartiallyRefunded)],
            listed.Items.Select(r => (r.OrderId, r.Closure)).OrderBy(r => r.OrderId)
        );

        // Needing no invoice, the whole one is neither held nor said to be invoiced elsewhere — whatever a screen opened
        // before the closure still offers. The one closed in part may be held.
        var ikas = new FakeIkas();
        var orders = Orders(Issuer(check, new FakePayFlex(), ikas), check, ikas);
        Assert.Equal(
            InvoicingErrors.NotDeferrable,
            (
                await new DeferOrderInvoiceCommandHandler(orders, admin).Handle(
                    new DeferOrderInvoiceCommand("o-cancelled"),
                    CancellationToken.None
                )
            ).Error
        );
        Assert.Equal(
            InvoicingErrors.NotUnresolved,
            (
                await new MarkOrderInvoicedElsewhereCommandHandler(orders, admin).Handle(
                    new MarkOrderInvoicedElsewhereCommand("o-refunded"),
                    CancellationToken.None
                )
            ).Error
        );
        Assert.True(
            (
                await new DeferOrderInvoiceCommandHandler(orders, admin).Handle(
                    new DeferOrderInvoiceCommand("o-partly"),
                    CancellationToken.None
                )
            ).IsSuccess
        );
    }

    [RequiresDockerFact]
    public async Task AnOrderReallyInvoiced_IsNotLeftWithoutAnInvoice_InTheModeThatCouldNotInvoiceIt()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);

        // The demo could make nothing of the order once; live, the tenant then invoiced it.
        await using (var db = fixture.CreateContext(admin))
        {
            db.Invoices.Add(
                Invoice.Unissuable(
                    InvoiceSource.Order(admin.TenantId!.Value, MarketplaceChannel.Ikas, "o-1", "1001"),
                    InvoicingMode.Simulation,
                    InvoiceOrigin.Automatic,
                    InvoicingErrors.NothingToInvoice,
                    Now
                )
            );
            await db.SaveChangesAsync();

            var payFlex = new FakePayFlex
            {
                SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "ARI2026000000009", 9, "https://view/9"),
            };
            Assert.Equal(
                InvoiceStatus.Issued,
                (await IssueAsync(db, admin, new FakeIkas(Order()), payFlex, allowLive: true)).Value.Status
            );
        }

        await using (var db = fixture.CreateContext(admin))
        {
            (await db.InvoicingSettings.SingleAsync()).ChangeMode(InvoicingMode.Simulation);
            await db.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext(admin);
        Assert.Equal(2, await check.Invoices.CountAsync());
        var listed = (
            await new GetUnresolvedOrderInvoicesQueryHandler(check, admin).Handle(
                new GetUnresolvedOrderInvoicesQuery(),
                CancellationToken.None
            )
        ).Value;
        Assert.Empty(listed.Items);
    }

    [RequiresDockerFact]
    public async Task DeletingATenant_TakesItsPayFlexPassword_ButKeepsItsInvoices()
    {
        int tenantId;
        await using (var db = fixture.CreateContext())
        {
            var tenant = new Domain.Tenants.Tenant { Name = "Goldman" };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var admin = FakeCurrentUser.OnTenant(tenantId);
        await using (var db = fixture.CreateContext(admin))
        {
            var settings = Settings();
            settings.SetPayFlexAccount(
                Account(),
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(tenantId)),
                Now
            );
            db.InvoicingSettings.Add(settings);
            var draft = OrderInvoiceDraft.Prepare(Settings(), Order()).Value;
            db.Invoices.Add(
                Invoice.Claim(
                    InvoiceSource.Order(tenantId, MarketplaceChannel.Ikas, "o-1", "1001"),
                    InvoicingMode.Simulation,
                    new InvoiceAttempt(
                        InvoiceKind.EArchive,
                        false,
                        InvoiceOrigin.Manual,
                        draft.Plan,
                        Seller,
                        Carrier,
                        null,
                        Now
                    )
                )
            );
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
        {
            db.Tenants.Remove(await db.Tenants.SingleAsync(t => t.Id == tenantId));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        Assert.False(await read.InvoicingSettings.IgnoreQueryFilters().AnyAsync(s => s.TenantId == tenantId));
        Assert.True(await read.Invoices.IgnoreQueryFilters().AnyAsync(i => i.TenantId == tenantId));
    }

    /// <summary>The bus an open tab would hear the run's notifications on.</summary>
    private sealed class RecordingBus : INotificationEventBus
    {
        public List<NotificationSseEvent> Published { get; } = [];

        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) =>
            throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) => Published.Add(evt);
    }

    private static InvoiceAutoIssueRun AutoRun(
        ApplicationDbContext db,
        IIkasClient ikas,
        IPayFlexClient? payFlex = null,
        AccessLevel access = AccessLevel.Full,
        RecordingBus? bus = null,
        DateTimeOffset? at = null,
        bool allowLive = false
    )
    {
        var issuer = Issuer(db, payFlex ?? new FakePayFlex(), ikas, allowLive, at);
        var notifier = new InvoicingNotifier(
            new TenantOwnerNotifier(db, new RoleQueries(db), bus ?? new RecordingBus())
        );
        var time = new FixedTimeProvider(at ?? Now);
        return new InvoiceAutoIssueRun(
            db,
            issuer,
            SettingsOf(db, allowLive),
            Orders(issuer, db, ikas),
            new IkasCredentialsReader(db, Protector),
            ikas,
            new FixedSubscription(access, modules: TenantModules.Marketplace),
            notifier,
            new OrderClosureCheck(
                db,
                ikas,
                new IkasCredentialsReader(db, Protector),
                notifier,
                time,
                NullLogger<OrderClosureCheck>.Instance
            ),
            time,
            NullLogger<InvoiceAutoIssueRun>.Instance
        );
    }

    /// <summary>A turn of the automatic run, on a context of its own in the tenant's scope, as the job runs
    /// it.</summary>
    private async Task TurnAsync(
        FakeCurrentUser tenant,
        IIkasClient ikas,
        IPayFlexClient? payFlex = null,
        RecordingBus? bus = null,
        AccessLevel access = AccessLevel.Full,
        DateTimeOffset? at = null,
        bool allowLive = false
    )
    {
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant.TenantId!.Value));
        await AutoRun(db, ikas, payFlex, access, bus, at, allowLive)
            .RunAsync(tenant.TenantId.Value, CancellationToken.None);
    }

    /// <summary>A tenant with a row of its own in Tenants — what a user of it needs.</summary>
    private async Task<FakeCurrentUser> TenantAsync()
    {
        await using var db = fixture.CreateContext();
        var tenant = new Domain.Tenants.Tenant { Name = $"Tenant {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return FakeCurrentUser.OnTenant(tenant.Id);
    }

    /// <summary>A tenant of its own on a plan of <paramref name="modules"/> — what the dispatcher reads a tenant's modules from.</summary>
    private async Task<FakeCurrentUser> OnPlanAsync(TenantModules modules)
    {
        var tenant = await TenantAsync();
        await using var db = fixture.CreateContext(tenant);
        var plan = SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", modules, null);
        db.SubscriptionPlans.Add(plan);
        await db.SaveChangesAsync();
        db.Subscriptions.Add(
            Subscription.Create(
                tenant.TenantId!.Value,
                plan,
                BillingCycle.Monthly,
                new DateOnly(2026, 10, 1),
                seatCount: 1
            )
        );
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>The tenant's owner — a TenantAdmin, who alone invoices — so the run's notifications have someone to reach.</summary>
    private async Task<int> OwnerAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext();
        var name = $"own{Guid.NewGuid():N}"[..16];
        var owner = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            TenantId = tenant.TenantId,
        };
        db.Users.Add(owner);
        await db.SaveChangesAsync();

        var role = await db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == "TENANTADMIN");
        if (role is null)
        {
            role = new IdentityRole<int> { Name = Roles.TenantAdmin, NormalizedName = "TENANTADMIN" };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        db.UserRoles.Add(new IdentityUserRole<int> { UserId = owner.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        return owner.Id;
    }

    private async Task<InvoicingSettings> SettingsOfAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        return await db.InvoicingSettings.AsNoTracking().SingleAsync();
    }

    /// <summary>
    /// The owner's notifications, each checked to carry the owner's tenant: the save stamps a row with its turn's
    /// tenant, and a row stamped with none, or another, would never reach the owner's bell.
    /// </summary>
    private async Task<List<Notification>> NotificationsOfAsync(int ownerId)
    {
        await using var db = fixture.CreateContext();
        var tenant = await db
            .Users.IgnoreQueryFilters()
            .Where(u => u.Id == ownerId)
            .Select(u => u.TenantId)
            .SingleAsync();
        var rows = await db
            .Notifications.IgnoreQueryFilters()
            .Where(n => n.RecipientUserId == ownerId)
            .OrderBy(n => n.Id)
            .ToListAsync();
        Assert.All(rows, row => Assert.Equal(tenant, row.TenantId));
        return rows;
    }

    /// <summary>The run's orders: one it should invoice, and one of each it must leave alone.</summary>
    private static FakeIkas RunOrders() =>
        new(
            Order("paid-after", orderedAt: Now.AddHours(-1)),
            Order("paid-before", orderedAt: Now.AddHours(-3)),
            Order("unpaid", paymentStatus: "WAITING", orderedAt: Now.AddHours(-1)),
            Order("invoiced-in-ikas", invoiceCount: 1, orderedAt: Now.AddHours(-1)),
            Order("cancelled", status: "CANCELLED", orderedAt: Now.AddHours(-1))
        );

    [RequiresDockerFact]
    public async Task TheAutomaticRun_InvoicesOnlyPaidOrdersPlacedAfterItWasSwitchedOn()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-2)));
        var ikas = RunOrders();

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas);

        await using var check = fixture.CreateContext(tenant);
        var invoice = await check.Invoices.SingleAsync();
        Assert.Equal(
            ("paid-after", InvoiceOrigin.Automatic, InvoiceStatus.Issued),
            (invoice.ExternalOrderId, invoice.Origin, invoice.Status)
        );
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_RecordsAnOrderClosedInPart_AndTellsTheOwner_ButSkipsOneClosedWhole()
    {
        // Both orders still read CREATED, as ikas leaves them after a line is cancelled or refunded — the payment
        // PARTIALLY_PAID after the cancel, OVER_PAID after the refund (verified in the ikas dev store): only the lines say.
        var tenant = await InvoicingTenantAsync(
            also: s => s.SetAutoIssue(true, Now.AddHours(-5)),
            on: await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(
            Order("line-cancelled", paymentStatus: "PARTIALLY_PAID", orderedAt: Now.AddHours(-2)) with
            {
                Lines =
                [
                    new IkasInvoiceSourceLine("Yüzük", 1m, "DELIVERED"),
                    new IkasInvoiceSourceLine("Kolye", 1m, "CANCELLED"),
                ],
            },
            Order("line-refunded", paymentStatus: "OVER_PAID", orderedAt: Now.AddHours(-1)) with
            {
                Lines = [new IkasInvoiceSourceLine("Yüzük", 1m, "REFUNDED")],
            }
        );

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas);

        // The part that stands still needs an invoice from elsewhere: on the list, and the owner told once. The order
        // refunded whole needs none, and leaves no trace.
        await using var check = fixture.CreateContext(tenant);
        var row = await check.Invoices.SingleAsync();
        // What closed is on the row from the refusal: the closure check read the order before the row existed.
        Assert.Equal(
            (
                "line-cancelled",
                InvoiceStatus.Unissuable,
                InvoicingErrors.OrderPartlyClosed.Code,
                (OrderClosure?)OrderClosure.PartiallyCancelled
            ),
            (row.ExternalOrderId, row.Status, row.ErrorCode, row.ChannelClosure)
        );
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.OrderNotInvoiced, told.Type);
        Assert.Contains("\"orderId\":\"line-cancelled\"", told.Payload);
        Assert.NotNull((await SettingsOfAsync(tenant)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_ReadsAnOrderItsListRowCallsClosedInPart_AndRecordsIt()
    {
        // The list row alone says "in part" — on the order or its parcel — with the payment still PAID, or OVER_PAID as a
        // refund in part leaves it in ikas: the run must read it whole rather than pass it over, or the part that stands
        // goes without an invoice and nobody hears of it. One closed whole, and one over-paid or part-paid with nothing
        // closed, are not.
        var tenant = await InvoicingTenantAsync(
            also: s => s.SetAutoIssue(true, Now.AddHours(-5)),
            on: await TenantAsync()
        );
        var ikas = new FakeIkas(
            Order("parcel-partly", packageStatus: "PARTIALLY_CANCELLED", orderedAt: Now.AddHours(-4)),
            Order(
                "order-partly",
                status: "PARTIALLY_REFUNDED",
                paymentStatus: "OVER_PAID",
                orderedAt: Now.AddHours(-3)
            ),
            Order("parcel-whole", packageStatus: "CANCELLED", orderedAt: Now.AddHours(-2)),
            Order("over-paid", paymentStatus: "OVER_PAID", orderedAt: Now.AddHours(-1)),
            Order("part-paid", paymentStatus: "PARTIALLY_PAID", orderedAt: Now.AddMinutes(-30))
        );

        await TurnAsync(tenant, ikas);

        await using var check = fixture.CreateContext(tenant);
        var rows = await check.Invoices.OrderBy(i => i.ExternalOrderId).ToListAsync();
        Assert.Equal(
            [
                ("order-partly", InvoicingErrors.OrderPartlyClosed.Code, (OrderClosure?)OrderClosure.PartiallyRefunded),
                (
                    "parcel-partly",
                    InvoicingErrors.OrderPartlyClosed.Code,
                    (OrderClosure?)OrderClosure.PartiallyCancelled
                ),
            ],
            rows.Select(r => (r.ExternalOrderId, r.ErrorCode, r.ChannelClosure))
        );
        Assert.All(rows, r => Assert.Equal(InvoiceStatus.Unissuable, r.Status));
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_LeavesASuspendedTenantAlone()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-2)));

        await TurnAsync(tenant, RunOrders(), access: AccessLevel.ReadOnly);

        await using var check = fixture.CreateContext(tenant);
        Assert.False(await check.Invoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_LeavesATenantThatSwitchedItOff()
    {
        var tenant = await InvoicingTenantAsync();
        var ikas = RunOrders();

        await TurnAsync(tenant, ikas);

        Assert.Empty(ikas.AskedSince);
    }

    [RequiresDockerFact]
    public async Task TheRunsTenants_AreThoseInvoicingByThemselves_AndThoseWithAnInvoiceUnsettled()
    {
        var automatic = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now));
        var halted = await InvoicingTenantAsync(also: s =>
        {
            s.SetAutoIssue(true, Now);
            s.HaltAutoIssue(AutoIssueHalt.Settings, Now);
        });
        var pending = await InvoicingTenantAsync();
        var liveNotRecorded = await InvoicingTenantAsync();
        var settled = await InvoicingTenantAsync();

        await using (var db = fixture.CreateContext())
        {
            db.Invoices.AddRange(
                Claimed(pending, InvoicingMode.PayFlexTest),
                Issued(Claimed(liveNotRecorded, InvoicingMode.PayFlexLive)),
                Issued(Claimed(settled, InvoicingMode.PayFlexTest))
            );
            await db.SaveChangesAsync();
        }

        await using var run = fixture.CreateContext(DataScope.Platform);
        var tenants = await AutoRun(run, new FakeIkas()).TenantsAsync(CancellationToken.None);

        Assert.Contains(automatic.TenantId!.Value, tenants);
        Assert.Contains(pending.TenantId!.Value, tenants);
        Assert.Contains(liveNotRecorded.TenantId!.Value, tenants);
        // Halted, it waits for its owner; settled, there is nothing to ask after.
        Assert.DoesNotContain(halted.TenantId!.Value, tenants);
        Assert.DoesNotContain(settled.TenantId!.Value, tenants);

        static Invoice Claimed(FakeCurrentUser tenant, InvoicingMode mode) =>
            Invoice.Claim(
                InvoiceSource.Order(tenant.TenantId!.Value, MarketplaceChannel.Ikas, "o-1", "1001"),
                mode,
                new InvoiceAttempt(
                    InvoiceKind.EArchive,
                    false,
                    InvoiceOrigin.Automatic,
                    SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, 20m, []).Value,
                    Seller,
                    Carrier,
                    Account().InstitutionId,
                    // Claimed a while ago: a pending one has had time to arrive, and is due a question.
                    Now.AddHours(-1)
                )
            );

        static Invoice Issued(Invoice invoice)
        {
            invoice.MarkSent("KGA2026000000001", 1, viewUrl: null);
            invoice.MarkIssued(Now, invoiceNumber: null, viewUrl: null);
            return invoice;
        }
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_InvoicesEveryNewOrder_OldestFirst_AndMovesItsCheckpoint()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(
            Order("third", orderedAt: Now.AddHours(-1)),
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );

        await TurnAsync(tenant, ikas);

        await using var check = fixture.CreateContext(tenant);
        Assert.Equal(
            ["first", "second", "third"],
            await check.Invoices.OrderBy(i => i.Id).Select(i => i.ExternalOrderId).ToListAsync()
        );
        Assert.Equal(Now, (await SettingsOfAsync(tenant)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_ReadsFromItsCheckpoint_LessTheOverlap()
    {
        var tenant = await InvoicingTenantAsync(also: s =>
        {
            s.SetAutoIssue(true, Now.AddHours(-3));
            s.AdvanceAutoIssue(Now.AddHours(-1));
        });
        var ikas = new FakeIkas();

        await TurnAsync(tenant, ikas);

        Assert.Equal(Now.AddHours(-1) - InvoiceAutoIssueRun.Overlap, Assert.Single(ikas.AskedSince));
    }

    [RequiresDockerFact]
    public async Task PayFlexNotAnswering_EndsTheTurn_AndLeavesTheCheckpointForTheNext()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );
        var payFlex = new FakePayFlex
        {
            SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable),
        };

        await TurnAsync(tenant, ikas, payFlex);

        // One call, not one per order — and the one sent is kept pending, to be asked about.
        Assert.Single(payFlex.Sent);
        await using var check = fixture.CreateContext(tenant);
        Assert.Equal(InvoiceStatus.Pending, (await check.Invoices.SingleAsync()).Status);
        Assert.Equal(Now.AddHours(-5), (await SettingsOfAsync(tenant)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task ARefusedOrder_IsMarked_TheOwnerTold_AndTheTurnGoesOn()
    {
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.SetAutoIssue(true, Now.AddHours(-5)),
            await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı VKN 1234567890 hatalı"),
        };
        var bus = new RecordingBus();

        await TurnAsync(tenant, ikas, payFlex, bus);
        await TurnAsync(tenant, ikas, payFlex, bus);

        // Each refused once — never tried again by the run — and the owner told once for each.
        Assert.Equal(2, payFlex.Sent.Count);
        await using var check = fixture.CreateContext(tenant);
        Assert.All(await check.Invoices.ToListAsync(), i => Assert.Equal(InvoiceStatus.Failed, i.Status));
        var told = await NotificationsOfAsync(owner);
        Assert.Equal(2, told.Count);
        Assert.All(told, n => Assert.Equal(NotificationType.OrderNotInvoiced, n.Type));
        Assert.Contains("\"orderId\":\"first\"", told[0].Payload);
        Assert.DoesNotContain("1234567890", told[0].Payload);
        Assert.Equal(2, bus.Published.Count);
        Assert.Equal(Now, (await SettingsOfAsync(tenant)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task APayFlexAccountRefused_HaltsTheTenant_AndTheOwnerIsToldOnce()
    {
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.SetAutoIssue(true, Now.AddHours(-5)),
            await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(
                PayFlexOutcome.Refused,
                Code: "1375",
                Reason: "Girdiğiniz bilgiler hatalıdır."
            ),
        };

        await TurnAsync(tenant, ikas, payFlex);
        await TurnAsync(tenant, ikas, payFlex);

        // The wrong password is the account's, not the order's: one send, then nothing until the owner fixes it.
        Assert.Single(payFlex.Sent);
        var settings = await SettingsOfAsync(tenant);
        Assert.Equal(AutoIssueHalt.PayFlexAccount, settings.AutoIssueHalt);
        Assert.Equal(Now.AddHours(-5), settings.AutoIssueCheckedUntil);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.AutoInvoicingHalted, told.Type);
        // By name: the bell looks the reason up as notification.halt.PayFlexAccount.
        Assert.Contains("\"reason\":\"PayFlexAccount\"", told.Payload);
    }

    [RequiresDockerFact]
    public async Task ARevokedIkasApp_HaltsTheTenant_UntilItIsReconnected()
    {
        var tenant = await InvoicingTenantAsync(
            also: s => s.SetAutoIssue(true, Now.AddHours(-5)),
            on: await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)))
        {
            Failing = MarketplaceErrors.CredentialsRejected,
        };

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas);

        // Not asked again: every refused call feeds the error rate at which ikas locks the tenant's app out.
        Assert.Single(ikas.AskedSince);
        Assert.Equal(AutoIssueHalt.IkasConnection, (await SettingsOfAsync(tenant)).AutoIssueHalt);
        Assert.Single(await NotificationsOfAsync(owner));
    }

    /// <summary>
    /// ikas refusing to record an invoice is the tenant's app as much as the invoice — one not allowed to change orders
    /// refuses every one — and a refused call counts toward the rate at which ikas locks the app out. Sun Jewel's
    /// unrecorded invoices, all asked in one turn, were half its calls. One refusal ends the turn's recording; the
    /// turn still issues, since the invoice is owed to the buyer whatever ikas shows of it.
    /// </summary>
    [RequiresDockerFact]
    public async Task IkasRefusingAnInvoice_EndsTheTurnsRecording_ButNotItsIssuing()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexLive, s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(
            Order("o-1", orderedAt: Now.AddHours(-3)),
            Order("o-2", orderedAt: Now.AddHours(-2)),
            Order("o-3", orderedAt: Now.AddHours(-1))
        )
        {
            RecordFailing = MarketplaceErrors.RequestRejected,
        };
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000001", 1, "https://view/1"),
        };
        foreach (var orderId in new[] { "o-1", "o-2" })
        {
            await using var db = fixture.CreateContext(tenant);
            Assert.True((await IssueAsync(db, tenant, ikas, payFlex, allowLive: true, orderId: orderId)).IsSuccess);
        }
        ikas.RecordAttempts = 0;

        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(10), allowLive: true);

        // One for the first unrecorded invoice, one for o-3 as it is issued — never the second unrecorded one.
        Assert.Equal(2, ikas.RecordAttempts);
        await using var check = fixture.CreateContext(tenant);
        var invoices = await check.Invoices.ToListAsync();
        Assert.Equal(["o-1", "o-2", "o-3"], invoices.Select(i => i.ExternalOrderId).Order());
        Assert.All(invoices, i => Assert.Null(i.ChannelRecordedAt));
        Assert.Null((await SettingsOfAsync(tenant)).AutoIssueHalt);
    }

    [RequiresDockerFact]
    public async Task IkasNotAnswering_EndsTheTurnQuietly()
    {
        var tenant = await InvoicingTenantAsync(
            also: s => s.SetAutoIssue(true, Now.AddHours(-5)),
            on: await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)))
        {
            Failing = MarketplaceErrors.Unavailable,
        };

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas);

        Assert.Equal(2, ikas.AskedSince.Count);
        Assert.Null((await SettingsOfAsync(tenant)).AutoIssueHalt);
        Assert.Empty(await NotificationsOfAsync(owner));
    }

    [RequiresDockerFact]
    public async Task AnOrderInAnotherCurrency_IsRecordedAsUnissuable_TheOwnerTold_AndNotTriedAgain()
    {
        var tenant = await InvoicingTenantAsync(
            also: s => s.SetAutoIssue(true, Now.AddHours(-5)),
            on: await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1)));

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas);

        await using var check = fixture.CreateContext(tenant);
        var row = await check.Invoices.SingleAsync();
        Assert.Equal((InvoiceStatus.Unissuable, "Invoicing.Invoice.UnsupportedCurrency"), (row.Status, row.ErrorCode));
        Assert.Equal([NotificationType.OrderNotInvoiced], (await NotificationsOfAsync(owner)).Select(n => n.Type));
    }

    [RequiresDockerFact]
    public async Task AnOrderClosedInPart_NeverTriedHere_IsRecordedAsSuch_AndMarkedInvoicedElsewhere()
    {
        // A tenant invoicing by hand: the preview refuses the order and tells the owner to press "Başka yerde kestim" — with
        // no row yet, which only the automatic run would have made.
        var tenant = await InvoicingTenantAsync();
        var ikas = new FakeIkas(
            Order("partly") with
            {
                Lines =
                [
                    new IkasInvoiceSourceLine("Yüzük", 1m, "DELIVERED"),
                    new IkasInvoiceSourceLine("Kolye", 1m, "CANCELLED"),
                ],
            },
            Order("whole") with
            {
                Lines = [new IkasInvoiceSourceLine("Yüzük", 1m, "CANCELLED")],
            },
            Order("open")
        );

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal(InvoiceStatus.InvoicedElsewhere, (await MarkAsync(db, "partly")).Value.Status);
            // Closed whole, it needs no invoice from anywhere; nothing closed, it is simply issued.
            Assert.Equal(InvoicingErrors.NotUnresolved, (await MarkAsync(db, "whole")).Error);
            Assert.Equal(InvoicingErrors.NotInvoiced, (await MarkAsync(db, "open")).Error);
        }

        // Taken back, it would be on the list as the run would have put it there: unissuable, closed in part.
        await using var check = fixture.CreateContext(tenant);
        var row = await check.Invoices.SingleAsync();
        Assert.Equal(
            (
                "partly",
                (InvoiceStatus?)InvoiceStatus.Unissuable,
                InvoicingErrors.OrderPartlyClosed.Code,
                (OrderClosure?)OrderClosure.PartiallyCancelled,
                InvoiceOrigin.Manual
            ),
            (row.ExternalOrderId, row.StatusBeforeElsewhere, row.ErrorCode, row.ChannelClosure, row.Origin)
        );

        Task<Result<InvoiceStateDto>> MarkAsync(ApplicationDbContext db, string orderId) =>
            new MarkOrderInvoicedElsewhereCommandHandler(
                Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
                tenant
            ).Handle(new MarkOrderInvoicedElsewhereCommand(orderId), CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task AnOrderInvoicedElsewhere_LeavesTheList_AndOnlyOnce_UntilTheMarkIsTakenBack()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        await TurnAsync(tenant, new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1))));

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal("dollars", Assert.Single((await UnresolvedAsync(db, tenant)).Items).OrderId);

            var marked = await MarkElsewhereAsync(db, tenant);
            Assert.Equal(InvoiceStatus.InvoicedElsewhere, marked.Value.Status);
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Empty((await UnresolvedAsync(db, tenant)).Items);
            Assert.Equal(InvoicingErrors.NotUnresolved, (await MarkElsewhereAsync(db, tenant)).Error);
        }

        // Pressed by mistake: taken back, the order is on the list again as it was — unissuable, with its reason.
        await using (var db = fixture.CreateContext(tenant))
        {
            var undone = await UndoElsewhereAsync(db, tenant);
            Assert.Equal(
                (InvoiceStatus.Unissuable, "Invoicing.Invoice.UnsupportedCurrency"),
                (undone.Value.Status, undone.Value.ErrorCode)
            );
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal("dollars", Assert.Single((await UnresolvedAsync(db, tenant)).Items).OrderId);
            Assert.Equal(InvoicingErrors.NotInvoicedElsewhere, (await UndoElsewhereAsync(db, tenant)).Error);
        }

        // Marked again, and the invoice cut elsewhere is recorded in ikas since: it was invoiced, so it stays off the list.
        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoiceStatus.InvoicedElsewhere, (await MarkElsewhereAsync(db, tenant)).Value.Status);
        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal(
                InvoicingErrors.InvoicedInIkas,
                (await UndoElsewhereAsync(db, tenant, invoicedInIkas: true)).Error
            );
            Assert.Empty((await UnresolvedAsync(db, tenant)).Items);
        }

        static async Task<PaginatedList<UnresolvedOrderInvoiceDto>> UnresolvedAsync(
            ApplicationDbContext db,
            FakeCurrentUser tenant
        ) =>
            (
                await new GetUnresolvedOrderInvoicesQueryHandler(db, tenant).Handle(
                    new GetUnresolvedOrderInvoicesQuery(),
                    CancellationToken.None
                )
            ).Value;

        static Task<Result<InvoiceStateDto>> MarkElsewhereAsync(ApplicationDbContext db, FakeCurrentUser tenant)
        {
            var ikas = new FakeIkas();
            return new MarkOrderInvoicedElsewhereCommandHandler(
                Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
                tenant
            ).Handle(new MarkOrderInvoicedElsewhereCommand("dollars"), CancellationToken.None);
        }

        static Task<Result<InvoiceStateDto>> UndoElsewhereAsync(
            ApplicationDbContext db,
            FakeCurrentUser tenant,
            bool invoicedInIkas = false
        )
        {
            var ikas = new FakeIkas(
                Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1), invoiceCount: invoicedInIkas ? 1 : 0)
            );
            return new UndoOrderInvoicedElsewhereCommandHandler(
                Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
                tenant
            ).Handle(new UndoOrderInvoicedElsewhereCommand("dollars"), CancellationToken.None);
        }
    }

    [RequiresDockerFact]
    public async Task AHeldOrder_LeavesTheList_AndTheRunNeverTriesIt()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        await TurnAsync(tenant, new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1))));

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal("dollars", Assert.Single((await UnresolvedAsync(db, tenant)).Items).OrderId);

            var held = await DeferAsync(db, tenant);
            Assert.Equal(InvoiceStatus.Deferred, held.Value.Status);
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Empty((await UnresolvedAsync(db, tenant)).Items);
            Assert.Equal(InvoicingErrors.NotDeferrable, (await DeferAsync(db, tenant)).Error);
        }

        // The order is a lira order in ikas now, one the run would invoice. Held, it is left alone all the same.
        var payFlex = new FakePayFlex();
        await TurnAsync(tenant, new FakeIkas(Order("dollars", orderedAt: Now.AddHours(-1))), payFlex);

        Assert.Empty(payFlex.Sent);
        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal(InvoiceStatus.Deferred, (await db.Invoices.SingleAsync()).Status);
            Assert.Empty((await UnresolvedAsync(db, tenant)).Items);
        }

        // An order nobody recorded has nothing to hold.
        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoicingErrors.NotInvoiced, (await DeferAsync(db, tenant, "unknown")).Error);

        static async Task<PaginatedList<UnresolvedOrderInvoiceDto>> UnresolvedAsync(
            ApplicationDbContext db,
            FakeCurrentUser tenant
        ) =>
            (
                await new GetUnresolvedOrderInvoicesQueryHandler(db, tenant).Handle(
                    new GetUnresolvedOrderInvoicesQuery(),
                    CancellationToken.None
                )
            ).Value;

        static Task<Result<InvoiceStateDto>> DeferAsync(
            ApplicationDbContext db,
            FakeCurrentUser tenant,
            string orderId = "dollars"
        )
        {
            var ikas = new FakeIkas();
            return new DeferOrderInvoiceCommandHandler(
                Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
                tenant
            ).Handle(new DeferOrderInvoiceCommand(orderId), CancellationToken.None);
        }
    }

    [RequiresDockerFact]
    public async Task AHeldOrder_MayBeMarkedInvoicedElsewhere_AndTakenBack_HeldAsItWas()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        await TurnAsync(tenant, new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1))));
        await using (var db = fixture.CreateContext(tenant))
        {
            var row = await db.Invoices.SingleAsync();
            row.Defer();
            await db.SaveChangesAsync();
        }

        // Held, the order still has no invoice: the owner cut one elsewhere and says so, as the drawer offers.
        await using (var db = fixture.CreateContext(tenant))
        {
            var ikas = new FakeIkas();
            var marked = await new MarkOrderInvoicedElsewhereCommandHandler(
                Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
                tenant
            ).Handle(new MarkOrderInvoicedElsewhereCommand("dollars"), CancellationToken.None);

            Assert.True(marked.IsSuccess, marked.IsFailure ? marked.Error.Code : null);
            Assert.Equal(InvoiceStatus.InvoicedElsewhere, marked.Value.Status);
        }

        // Pressed by mistake: taken back, it is held again — not put back on the list it was taken off.
        await using (var db = fixture.CreateContext(tenant))
        {
            var ikas = new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1)));
            var undone = await new UndoOrderInvoicedElsewhereCommandHandler(
                Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
                tenant
            ).Handle(new UndoOrderInvoicedElsewhereCommand("dollars"), CancellationToken.None);

            Assert.Equal(InvoiceStatus.Deferred, undone.Value.Status);
        }
    }

    [RequiresDockerFact]
    public async Task AHeldOrder_IsIssuedByHand_AndARefusalPutsItBackOnTheList()
    {
        // Held, the order is off the list, but nothing about the row says it was settled: the owner's own button issues it.
        var demo = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        await HoldAsync(demo);
        await using (var db = fixture.CreateContext(demo))
        {
            Assert.Empty((await UnresolvedAsync(db, demo)).Items);

            var issued = await IssueAsync(db, demo, new FakeIkas(Order("held")), orderId: "held");
            Assert.True(issued.IsSuccess, issued.IsFailure ? issued.Error.Code : null);
            Assert.Equal(InvoiceStatus.Issued, issued.Value.Status);
        }

        // Refused by PayFlex, it is a failed invoice like any other: on the list again, to be tried once more.
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)));
        await HoldAsync(tenant);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };
        await using (var db = fixture.CreateContext(tenant))
        {
            var refused = await IssueAsync(db, tenant, new FakeIkas(Order("held")), payFlex, orderId: "held");
            Assert.Equal("Invoicing.PayFlex.Rejected", refused.Error.Code);
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Equal(InvoiceStatus.Failed, (await db.Invoices.SingleAsync()).Status);
            Assert.Equal("held", Assert.Single((await UnresolvedAsync(db, tenant)).Items).OrderId);
        }

        // An order is held after the automatic run has recorded it as it stood: here, as a dollar order it cannot invoice.
        async Task HoldAsync(FakeCurrentUser forTenant)
        {
            await TurnAsync(forTenant, new FakeIkas(Order("held", currency: "USD", orderedAt: Now.AddHours(-1))));

            await using var db = fixture.CreateContext(forTenant);
            var row = await db.Invoices.SingleAsync();
            row.Defer();
            await db.SaveChangesAsync();
        }

        static async Task<PaginatedList<UnresolvedOrderInvoiceDto>> UnresolvedAsync(
            ApplicationDbContext db,
            FakeCurrentUser forTenant
        ) =>
            (
                await new GetUnresolvedOrderInvoicesQueryHandler(db, forTenant).Handle(
                    new GetUnresolvedOrderInvoicesQuery(),
                    CancellationToken.None
                )
            ).Value;
    }

    [RequiresDockerFact]
    public async Task ALiveInvoiceIkasAlreadyHas_IsNotWrittenAgain()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexLive);
        var ikas = new FakeIkas(Order());
        var payFlex = new FakePayFlex();

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(
                InvoiceStatus.Sent,
                (await IssueAsync(db, tenant, ikas, payFlex, allowLive: true)).Value.Status
            );

        // A write ikas took whose answer never reached us: the invoice is on the order already.
        ikas.Recorded.Add(new IkasOrderInvoiceRecord("o-1", "KGA2026000000001", false, [], null, Guid.Empty));

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(
                InvoiceStatus.Issued,
                (await RefreshAsync(db, tenant, ikas, payFlex, allowLive: true)).Value.Status
            );

        Assert.Single(ikas.Recorded);
        await using var check = fixture.CreateContext(tenant);
        Assert.NotNull((await check.Invoices.SingleAsync()).ChannelRecordedAt);
    }

    [RequiresDockerFact]
    public async Task ASentInvoicePayFlexCannotFindLater_StaysSent_AndIsNeverIssuedAgain()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex)).Value.Status);

        // Accepted and numbered: an inquiry that cannot find it — PayFlex slow to file it, another institution asked — is
        // not taken for "never arrived", which would open the order to a second legal invoice.
        payFlex.InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.NotFound, Code: "1008");
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoiceStatus.Sent,
                (await RefreshAsync(db, admin, ikas, payFlex, Now.AddHours(1))).Value.Status
            );
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        Assert.Single(payFlex.Sent);
    }

    [RequiresDockerFact]
    public async Task ALookThatWaitedItsTurn_AsksAboutTheInvoiceAsItNowIs()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex)).Value.Status);

        // This look read it sent; another settled it before this one got its turn.
        await using var looking = fixture.CreateContext(admin);
        var issuer = Issuer(looking, payFlex, ikas);
        var seen = (
            await issuer.FindForOrderAsync(
                MarketplaceChannel.Ikas,
                "o-1",
                InvoicingMode.PayFlexTest,
                CancellationToken.None
            )
        )!;
        await using (var other = fixture.CreateContext(admin))
        {
            (await other.Invoices.SingleAsync()).MarkIssued(Now, invoiceNumber: null, viewUrl: null);
            await other.SaveChangesAsync();
        }

        var refreshed = await issuer.RefreshAsync(
            admin.TenantId!.Value,
            await SettingsOfAsync(admin),
            seen.Id,
            CancellationToken.None
        );

        Assert.Equal(InvoiceStatus.Issued, refreshed.Value.Invoice.Status);
        Assert.Equal(0, payFlex.Inquiries);
    }

    [RequiresDockerFact]
    public async Task AnAttemptSentThroughAnotherInstitution_IsNeverTakenForLost()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable),
            InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.NotFound, Code: "1008"),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.PayFlexUnavailable, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        // The owner moves to another institution in the same environment: it has never heard of the attempt, and saying
        // so is not "never arrived" — the first may hold it.
        await using (var db = fixture.CreateContext(admin))
        {
            var settings = await db.InvoicingSettings.SingleAsync();
            settings.SetPayFlexAccount(
                Account() with
                {
                    InstitutionId = 9999,
                },
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(admin.TenantId!.Value)),
                Now
            );
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoicingErrors.PayFlexAccountChanged,
                (await RefreshAsync(db, admin, ikas, payFlex, Now.AddHours(1))).Error
            );
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        Assert.Equal(0, payFlex.Inquiries);
        Assert.Single(payFlex.Sent);
        await using var check = fixture.CreateContext(admin);
        var row = await check.Invoices.SingleAsync();
        Assert.Equal((InvoiceStatus.Pending, 4242L), (row.Status, row.PayFlexInstitutionId));
    }

    [RequiresDockerFact]
    public async Task AnAttemptPayFlexNeverHeardOf_IsTriedAgain_OnlyOnceItHasHadTimeToArrive()
    {
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable),
            InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.NotFound, Code: "1008"),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.PayFlexUnavailable, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoiceStatus.Pending,
                (await RefreshAsync(db, admin, ikas, payFlex, Now.AddMinutes(1))).Value.Status
            );
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(
                InvoiceStatus.Failed,
                (await RefreshAsync(db, admin, ikas, payFlex, Now.AddMinutes(3))).Value.Status
            );

        payFlex.SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000002", 43);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex)).Value.Status);

        await using var check = fixture.CreateContext(admin);
        Assert.Equal(2, (await check.Invoices.SingleAsync()).Attempt);
    }

    [RequiresDockerFact]
    public async Task AnInvoiceConfirmedInAnotherMode_IsNotIssued()
    {
        // Confirmed as a demo in a drawer opened before another tab moved the tenant to PayFlex.
        var admin = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();

        await using var db = fixture.CreateContext(admin);
        var issued = await IssueAsync(db, admin, new FakeIkas(Order()), payFlex, confirmed: InvoicingMode.Simulation);

        Assert.Equal(InvoicingErrors.ModeChanged, issued.Error);
        Assert.Empty(payFlex.Sent);
        Assert.False(await db.Invoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task AnOrderRefusedForTheAccount_GoesAgain_OnceTheOwnerHasFixedIt()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(
                PayFlexOutcome.Refused,
                Code: "1375",
                Reason: "Girdiğiniz bilgiler hatalıdır."
            ),
        };

        await TurnAsync(tenant, ikas, payFlex);
        Assert.Equal(AutoIssueHalt.PayFlexAccount, (await SettingsOfAsync(tenant)).AutoIssueHalt);

        // The owner saves the account again, and PayFlex takes it.
        await using (var db = fixture.CreateContext(tenant))
        {
            var settings = await db.InvoicingSettings.SingleAsync();
            settings.SetPayFlexAccount(
                Account(),
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(tenant.TenantId!.Value)),
                Now
            );
            await db.SaveChangesAsync();
        }
        payFlex.SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000003", 44);

        await TurnAsync(tenant, ikas, payFlex);

        await using var check = fixture.CreateContext(tenant);
        var invoices = await check.Invoices.OrderBy(i => i.Id).ToListAsync();
        Assert.Equal(["first", "second"], invoices.Select(i => i.ExternalOrderId));
        Assert.All(invoices, i => Assert.Equal(InvoiceStatus.Sent, i.Status));
        Assert.Equal(2, invoices[0].Attempt);
        Assert.Equal(3, payFlex.Sent.Count);
    }

    [RequiresDockerFact]
    public async Task TheOwnerSwitchingTheRunOff_EndsATurnBeforeItsNextOrder()
    {
        var tenant = await InvoicingTenantAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );
        ikas.OnRead = async orderId =>
        {
            if (orderId != "first")
                return;
            await using var db = fixture.CreateContext(tenant);
            (await db.InvoicingSettings.SingleAsync()).SetAutoIssue(false, Now);
            await db.SaveChangesAsync();
        };

        await TurnAsync(tenant, ikas);

        // The order already under way is finished; the next is not begun.
        await using var check = fixture.CreateContext(tenant);
        Assert.Equal("first", (await check.Invoices.SingleAsync()).ExternalOrderId);
    }

    [RequiresDockerFact]
    public async Task AnInvoiceRefusedOnItsWay_IsMarked_AndTheOwnerTold()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(Order());
        var payFlex = new FakePayFlex();

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(db, tenant, ikas, payFlex)).Value.Status);

        payFlex.InquiryAnswer = new PayFlexAnswer(
            PayFlexOutcome.Refused,
            Code: "E10",
            Reason: "Zarf GİB'e iletilemedi"
        );
        await TurnAsync(tenant, ikas, payFlex);
        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(10));

        await using var check = fixture.CreateContext(tenant);
        Assert.Equal(InvoiceStatus.Failed, (await check.Invoices.SingleAsync()).Status);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.OrderNotInvoiced, told.Type);
        Assert.Contains("\"status\":\"Failed\"", told.Payload);
    }

    [RequiresDockerFact]
    public async Task AnInvoiceRefusedOnItsWayForTheAccount_HaltsTheTenant_AndGoesAgainOnceFixed()
    {
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.SetAutoIssue(true, Now.AddHours(-5)),
            await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)));
        var payFlex = new FakePayFlex();

        await TurnAsync(tenant, ikas, payFlex);
        Assert.Single(payFlex.Sent);

        // Taken in, then refused at the envelope: the sender unit may not send it. No invoice of the tenant's fares better.
        payFlex.InquiryAnswer = new PayFlexAnswer(
            PayFlexOutcome.Refused,
            Code: PayFlexCodes.SenderPermissionMissing,
            Reason: "Gönderici Birim Yetkisi Yok"
        );
        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(10));
        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(20));

        // Halted as one refused at the send is, and not sent again while the account stays as it is.
        Assert.Single(payFlex.Sent);
        Assert.Equal(AutoIssueHalt.PayFlexAccount, (await SettingsOfAsync(tenant)).AutoIssueHalt);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.AutoInvoicingHalted, told.Type);

        // The account is saved again: the order goes again.
        await using (var db = fixture.CreateContext(tenant))
        {
            var settings = await db.InvoicingSettings.SingleAsync();
            settings.SetPayFlexAccount(
                Account(),
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(tenant.TenantId!.Value)),
                Now
            );
            await db.SaveChangesAsync();
        }
        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(30));

        Assert.Equal(2, payFlex.Sent.Count);
        await using var check = fixture.CreateContext(tenant);
        Assert.Equal(2, (await check.Invoices.SingleAsync()).Attempt);
    }

    [RequiresDockerFact]
    public async Task AnUnsettledInvoice_IsAskedEveryTurnForADay_ThenHourly()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var ikas = new FakeIkas(Order());
        var payFlex = new FakePayFlex
        {
            InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000001"),
        };

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoiceStatus.Sent, (await IssueAsync(db, tenant, ikas, payFlex)).Value.Status);

        await TurnAsync(tenant, ikas, payFlex);
        await TurnAsync(tenant, ikas, payFlex);
        Assert.Equal(1, payFlex.Inquiries);

        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(5));
        Assert.Equal(2, payFlex.Inquiries);

        var later = Now.AddDays(2);
        await TurnAsync(tenant, ikas, payFlex, at: later);
        await TurnAsync(tenant, ikas, payFlex, at: later.AddMinutes(5));
        Assert.Equal(3, payFlex.Inquiries);

        await TurnAsync(tenant, ikas, payFlex, at: later.AddMinutes(61));
        Assert.Equal(4, payFlex.Inquiries);
    }

    // ── Orders ikas cancelled or refunded: noticed every turn, the owner warned once ──────────────────────────────────

    /// <summary>An order invoice of the tenant's, claimed in <paramref name="mode"/> at <paramref name="attemptedAt"/> — pending.</summary>
    private static Invoice OrderRow(
        FakeCurrentUser tenant,
        string orderId,
        InvoicingMode mode = InvoicingMode.PayFlexTest,
        DateTimeOffset? attemptedAt = null,
        string number = "4346"
    ) =>
        Invoice.Claim(
            InvoiceSource.Order(tenant.TenantId!.Value, MarketplaceChannel.Ikas, orderId, number),
            mode,
            new InvoiceAttempt(
                InvoiceKind.EArchive,
                false,
                InvoiceOrigin.Automatic,
                SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, 20m, []).Value,
                Seller,
                Carrier,
                Account().InstitutionId,
                attemptedAt ?? Now.AddHours(-1)
            )
        );

    /// <summary><paramref name="invoice"/>, delivered by PayFlex under a number.</summary>
    private static Invoice Delivered(Invoice invoice)
    {
        invoice.MarkSent("KGA2026000000001", 1, viewUrl: null);
        invoice.MarkIssued(Now.AddMinutes(-50), invoiceNumber: null, viewUrl: null);
        return invoice;
    }

    private async Task SeedAsync(params Invoice[] invoices)
    {
        await using var db = fixture.CreateContext();
        db.Invoices.AddRange(invoices);
        await db.SaveChangesAsync();
    }

    private async Task<Invoice> OrderInvoiceAsync(FakeCurrentUser tenant, string orderId)
    {
        await using var db = fixture.CreateContext(tenant);
        return await db.Invoices.AsNoTracking().SingleAsync(i => i.ExternalOrderId == orderId);
    }

    /// <summary>The order as ikas shows it now, one piece on each line, every line in the status given for it.</summary>
    private static IkasOrderClosureSnapshot Snapshot(string orderId, params string[] lines) =>
        new(orderId, "CREATED", "DELIVERED", null, [.. lines.Select(status => new IkasLineState(status, 1m))]);

    [RequiresDockerFact]
    public async Task ARefundOfAnIssuedInvoice_WarnsTheOwnerOnce()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(tenant);
        await SeedAsync(Delivered(OrderRow(tenant, "refunded")));
        var ikas = new FakeIkas();
        ikas.Changed.Add(Snapshot("refunded", "REFUNDED", "REFUNDED"));
        var bus = new RecordingBus();

        await TurnAsync(tenant, ikas, bus: bus);
        await TurnAsync(tenant, ikas, bus: bus, at: Now.AddMinutes(5));

        // Seen twice, told once: the same refund read again is no news.
        Assert.Equal(2, ikas.AskedChangedSince.Count);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.InvoicedOrderClosed, told.Type);
        Assert.Contains("\"orderId\":\"refunded\"", told.Payload);
        Assert.Contains("\"invoiceNumber\":\"KGA2026000000001\"", told.Payload);
        Assert.Contains("\"closure\":\"Refunded\"", told.Payload);
        Assert.Single(bus.Published);

        var row = await OrderInvoiceAsync(tenant, "refunded");
        Assert.Equal(
            (OrderClosure.Refunded, Now, Now),
            (row.ChannelClosure, row.ChannelClosedAt, row.ClosureNotifiedAt)
        );
        Assert.Equal(InvoiceStatus.Issued, row.Status);
    }

    [RequiresDockerFact]
    public async Task APartialRefundThatBecomesFull_WarnsAgain()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(tenant);
        await SeedAsync(Delivered(OrderRow(tenant, "refunded")));
        var ikas = new FakeIkas();

        ikas.Changed.Add(Snapshot("refunded", "REFUNDED", "FULFILLED"));
        await TurnAsync(tenant, ikas);
        ikas.Changed.Clear();
        ikas.Changed.Add(Snapshot("refunded", "REFUNDED", "REFUNDED"));
        await TurnAsync(tenant, ikas, at: Now.AddMinutes(5));

        var told = await NotificationsOfAsync(owner);
        Assert.Equal(2, told.Count);
        Assert.All(told, n => Assert.Equal(NotificationType.InvoicedOrderClosed, n.Type));
        Assert.Contains("\"closure\":\"PartiallyRefunded\"", told[0].Payload);
        Assert.Contains("\"closure\":\"Refunded\"", told[1].Payload);
        Assert.Equal(OrderClosure.Refunded, (await OrderInvoiceAsync(tenant, "refunded")).ChannelClosure);
    }

    [RequiresDockerFact]
    public async Task ACancellationWhileThePendingInvoiceSettlesLater_WarnsAfterItSettles()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(tenant);
        // Sent this very moment: not yet due a question, so this turn leaves it pending.
        await SeedAsync(OrderRow(tenant, "cancelled", attemptedAt: Now));
        var ikas = new FakeIkas();
        ikas.Changed.Add(Snapshot("cancelled", "CANCELLED"));
        var payFlex = new FakePayFlex();

        await TurnAsync(tenant, ikas, payFlex);

        // Recorded, but nothing stands at PayFlex yet that the cancellation contradicts: no warning.
        var pending = await OrderInvoiceAsync(tenant, "cancelled");
        Assert.Equal((InvoiceStatus.Pending, OrderClosure.Cancelled), (pending.Status, pending.ChannelClosure));
        Assert.Empty(await NotificationsOfAsync(owner));

        // ikas has nothing new to say; PayFlex now answers that the invoice was delivered.
        ikas.Changed.Clear();
        await TurnAsync(tenant, ikas, payFlex, at: Now.AddMinutes(10));

        Assert.Equal(1, payFlex.Inquiries);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.InvoicedOrderClosed, told.Type);
        Assert.Contains("\"closure\":\"Cancelled\"", told.Payload);
        Assert.Equal(InvoiceStatus.Issued, (await OrderInvoiceAsync(tenant, "cancelled")).Status);
    }

    [RequiresDockerFact]
    public async Task IkasNotAnsweringTheCheck_KeepsTheWatermark_AndDoesNotHaltInvoicing()
    {
        var checkedUntil = Now.AddHours(-1);
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s =>
            {
                s.SetAutoIssue(true, Now.AddHours(-5));
                s.AdvanceClosureCheck(checkedUntil);
            },
            await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        await SeedAsync(Delivered(OrderRow(tenant, "refunded", attemptedAt: Now.AddHours(-4))));
        // The closure read alone goes unanswered: nothing for the owner to fix, and the issuing after it goes on.
        var ikas = new FakeIkas(Order("new", orderedAt: Now.AddHours(-1)))
        {
            ChangedFailing = MarketplaceErrors.Unavailable,
        };
        ikas.Changed.Add(Snapshot("refunded", "REFUNDED"));

        await TurnAsync(tenant, ikas);

        var settings = await SettingsOfAsync(tenant);
        Assert.Equal(checkedUntil, settings.ClosuresCheckedUntil);
        Assert.Null(settings.AutoIssueHalt);
        // The automatic part of the same turn went on: the new order was invoiced and its checkpoint moved.
        Assert.Single(ikas.AskedSince);
        Assert.Equal(Now, settings.AutoIssueCheckedUntil);
        Assert.Equal(InvoiceStatus.Sent, (await OrderInvoiceAsync(tenant, "new")).Status);
        Assert.Null((await OrderInvoiceAsync(tenant, "refunded")).ChannelClosure);
        Assert.Empty(await NotificationsOfAsync(owner));

        await TurnAsync(tenant, ikas, at: Now.AddMinutes(5));

        Assert.Equal(2, ikas.AskedChangedSince.Count);
        Assert.Equal(checkedUntil - InvoiceAutoIssueRun.Overlap, ikas.AskedChangedSince[0]);
        Assert.Equal(ikas.AskedChangedSince[0], ikas.AskedChangedSince[1]);
        Assert.Null((await SettingsOfAsync(tenant)).AutoIssueHalt);
    }

    [RequiresDockerFact]
    public async Task ARevokedIkasApp_FoundByTheCheck_StopsATenantInvoicingByHand_Quietly()
    {
        // A tenant invoicing by hand has no other call to ikas to find its app revoked: left unstopped, the check would ask
        // every five minutes for ever, feeding the error rate at which ikas locks the app out.
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(tenant);
        await SeedAsync(Delivered(OrderRow(tenant, "issued")));
        var ikas = new FakeIkas { ChangedFailing = MarketplaceErrors.CredentialsRejected };

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas, at: Now.AddMinutes(5));

        Assert.Single(ikas.AskedChangedSince);
        Assert.Equal(AutoIssueHalt.IkasConnection, (await SettingsOfAsync(tenant)).AutoIssueHalt);
        // The halt is told only of a run the owner switched on; this one never was.
        Assert.Empty(await NotificationsOfAsync(owner));
        await using var db = fixture.CreateContext(DataScope.Platform);
        Assert.DoesNotContain(tenant.TenantId!.Value, await AutoRun(db, ikas).TenantsAsync(CancellationToken.None));
    }

    [RequiresDockerFact]
    public async Task IkasDown_StillTellsAClosureAlreadyDue_Once()
    {
        var checkedUntil = Now.AddHours(-1);
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.AdvanceClosureCheck(checkedUntil),
            await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        // Recorded by an earlier look while its invoice was pending, delivered since: due a warning that needs no ikas.
        var row = OrderRow(tenant, "cancelled", attemptedAt: Now.AddHours(-3));
        row.RecordClosure(OrderClosure.Cancelled, Now.AddHours(-2));
        await SeedAsync(Delivered(row));
        var ikas = new FakeIkas { ChangedFailing = MarketplaceErrors.Unavailable };

        await TurnAsync(tenant, ikas);
        await TurnAsync(tenant, ikas, at: Now.AddMinutes(5));

        Assert.Equal(2, ikas.AskedChangedSince.Count);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.InvoicedOrderClosed, told.Type);
        Assert.Contains("\"closure\":\"Cancelled\"", told.Payload);
        // The look itself failed: the next reads the same stretch again.
        Assert.Equal(checkedUntil, (await SettingsOfAsync(tenant)).ClosuresCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task PayFlexDown_StillChecksClosures_ButIssuesNothing()
    {
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.SetAutoIssue(true, Now.AddHours(-5)),
            await TenantAsync()
        );
        var owner = await OwnerAsync(tenant);
        await SeedAsync(
            OrderRow(tenant, "unsettled", attemptedAt: Now.AddHours(-2)),
            Delivered(OrderRow(tenant, "refunded"))
        );
        var ikas = new FakeIkas(Order("new", orderedAt: Now.AddHours(-1)));
        ikas.Changed.Add(Snapshot("refunded", "REFUNDED"));
        var payFlex = new FakePayFlex
        {
            InquiryAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable),
        };

        await TurnAsync(tenant, ikas, payFlex);

        // PayFlex not answering stops what needs PayFlex; the closure check asks ikas alone, and goes on.
        Assert.Equal(1, payFlex.Inquiries);
        Assert.Empty(payFlex.Sent);
        Assert.Empty(ikas.AskedSince);
        Assert.Equal(OrderClosure.Refunded, (await OrderInvoiceAsync(tenant, "refunded")).ChannelClosure);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.InvoicedOrderClosed, told.Type);
        var settings = await SettingsOfAsync(tenant);
        Assert.Equal((Now, Now.AddHours(-5)), (settings.ClosuresCheckedUntil, settings.AutoIssueCheckedUntil));
        await using var check = fixture.CreateContext(tenant);
        Assert.False(await check.Invoices.AnyAsync(i => i.ExternalOrderId == "new"));
    }

    [RequiresDockerFact]
    public async Task AfterHoursDown_TheNextTurnAsksFromWhereItStopped()
    {
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.AdvanceClosureCheck(Now.AddHours(-5))
        );
        await SeedAsync(Delivered(OrderRow(tenant, "refunded", attemptedAt: Now.AddHours(-6))));
        var ikas = new FakeIkas();
        ikas.Changed.Add(Snapshot("refunded", "REFUNDED"));

        await TurnAsync(tenant, ikas);

        Assert.Equal(Now.AddHours(-5) - InvoiceAutoIssueRun.Overlap, Assert.Single(ikas.AskedChangedSince));
        Assert.Equal(Now, (await SettingsOfAsync(tenant)).ClosuresCheckedUntil);
        Assert.Equal(OrderClosure.Refunded, (await OrderInvoiceAsync(tenant, "refunded")).ChannelClosure);
    }

    [RequiresDockerFact]
    public async Task TheFirstCheck_AsksFromTheTenantsOldestOrderInvoice()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        await SeedAsync(Delivered(OrderRow(tenant, "older")));
        await SeedAsync(Delivered(OrderRow(tenant, "newer")));
        var ikas = new FakeIkas();

        await TurnAsync(tenant, ikas);

        var oldest = (await OrderInvoiceAsync(tenant, "older")).Created;
        Assert.Equal(oldest - InvoiceAutoIssueRun.Overlap, Assert.Single(ikas.AskedChangedSince));
        Assert.Equal(Now, (await SettingsOfAsync(tenant)).ClosuresCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task InvoicedElsewhere_IsNeverWarned_ButItsClosureIsKeptForAnUndo()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(tenant);
        var elsewhere = OrderRow(tenant, "elsewhere");
        elsewhere.MarkFailed("1200", "Alıcı hatalı");
        elsewhere.MarkInvoicedElsewhere();
        await SeedAsync(elsewhere);
        var ikas = new FakeIkas();
        ikas.Changed.Add(Snapshot("elsewhere", "REFUNDED"));

        await TurnAsync(tenant, ikas);

        // Nothing was issued from here to answer for, so nobody is told; but the mark undone by mistake puts back an order
        // that needs no invoice, not one on the list forever that every retry is refused.
        Assert.Single(ikas.AskedChangedSince);
        var row = await OrderInvoiceAsync(tenant, "elsewhere");
        Assert.Equal(
            (InvoiceStatus.InvoicedElsewhere, (OrderClosure?)OrderClosure.Refunded),
            (row.Status, row.ChannelClosure)
        );
        Assert.Empty(await NotificationsOfAsync(owner));

        row.UndoInvoicedElsewhere();
        Assert.True(row.NeedsNoInvoice);
    }

    [RequiresDockerFact]
    public async Task ATenantWithAutomaticInvoicingOff_IsStillChecked()
    {
        var manual = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            on: await OnPlanAsync(TenantModules.Marketplace)
        );
        var elsewhereOnly = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            on: await OnPlanAsync(TenantModules.Marketplace)
        );
        var leftTheMode = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            on: await OnPlanAsync(TenantModules.Marketplace)
        );
        var ikasRevoked = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s => s.HaltAutoIssue(AutoIssueHalt.IkasConnection, Now),
            on: await OnPlanAsync(TenantModules.Marketplace)
        );
        var downgraded = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            on: await OnPlanAsync(TenantModules.Core)
        );
        var noPlan = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        var elsewhere = OrderRow(elsewhereOnly, "o-1");
        elsewhere.MarkFailed("1200", "Alıcı hatalı");
        elsewhere.MarkInvoicedElsewhere();
        await SeedAsync(
            Delivered(OrderRow(manual, "refunded")),
            elsewhere,
            Delivered(OrderRow(ikasRevoked, "o-1")),
            Delivered(OrderRow(downgraded, "o-1")),
            Delivered(OrderRow(noPlan, "o-1"))
        );

        // A demo invoice, issued while the tenant was in the demo; it has since moved to PayFlex's test.
        var demo = OrderRow(leftTheMode, "o-1", InvoicingMode.Simulation);
        await SeedAsync(demo);
        await using (var db = fixture.CreateContext())
        {
            db.Invoices.Attach(demo);
            demo.IssueAsDemo(Now, 2026);
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(DataScope.Platform))
        {
            var tenants = await AutoRun(db, new FakeIkas()).TenantsAsync(CancellationToken.None);

            Assert.Contains(manual.TenantId!.Value, tenants);
            // An order marked invoiced elsewhere is watched as a refused one is: an undo puts it back on the list.
            Assert.Contains(elsewhereOnly.TenantId!.Value, tenants);
            // A demo invoice of a mode the tenant left is no invoice; a revoked ikas app asked again only feeds the rate at
            // which ikas locks it out.
            Assert.DoesNotContain(leftTheMode.TenantId!.Value, tenants);
            Assert.DoesNotContain(ikasRevoked.TenantId!.Value, tenants);
            // A plan without the online orders has no closure check to take a turn for (RunAsync skips it).
            Assert.DoesNotContain(downgraded.TenantId!.Value, tenants);
            Assert.DoesNotContain(noPlan.TenantId!.Value, tenants);
        }

        var ikas = new FakeIkas();
        ikas.Changed.Add(Snapshot("refunded", "REFUNDED"));
        await TurnAsync(manual, ikas);

        Assert.Empty(ikas.AskedSince);
        Assert.Equal(OrderClosure.Refunded, (await OrderInvoiceAsync(manual, "refunded")).ChannelClosure);
    }

    [Fact]
    public async Task TheUnresolvedList_RefusesAPageLargerThanItServes()
    {
        var result = await new GetUnresolvedOrderInvoicesQueryValidator(new FakeLocalizer()).ValidateAsync(
            new GetUnresolvedOrderInvoicesQuery { PageSize = QueryParamsBase.MaxPageSize + 1 }
        );

        Assert.False(result.IsValid);
    }

    // ── "İptal / İade" and "Hallettim", and the filters of both tabs ─────────────────────────────────────────────

    /// <summary>An order invoice delivered under a number, and the channel's word that it closed the order at <paramref name="closedAt"/>.</summary>
    private static Invoice ClosedRow(
        FakeCurrentUser tenant,
        string orderId,
        string number,
        OrderClosure closure,
        DateTimeOffset closedAt,
        InvoicingMode mode = InvoicingMode.PayFlexTest
    )
    {
        var invoice = Delivered(OrderRow(tenant, orderId, mode, number: number));
        invoice.RecordClosure(closure, closedAt);
        return invoice;
    }

    private static async Task<PaginatedList<ClosedOrderInvoiceDto>> ClosedAsync(
        ApplicationDbContext db,
        FakeCurrentUser tenant,
        GetClosedOrderInvoicesQuery? query = null
    ) =>
        (
            await new GetClosedOrderInvoicesQueryHandler(db, tenant).Handle(
                query ?? new GetClosedOrderInvoicesQuery(),
                CancellationToken.None
            )
        ).Value;

    private static Task<Result<InvoiceStateDto>> HandleClosureAsync(
        ApplicationDbContext db,
        FakeCurrentUser tenant,
        string orderId
    )
    {
        var ikas = new FakeIkas();
        return new HandleOrderClosureCommandHandler(
            Orders(Issuer(db, new FakePayFlex(), ikas), db, ikas),
            tenant,
            new FixedTimeProvider(Now)
        ).Handle(new HandleOrderClosureCommand(orderId), CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task TheClosedTab_ListsUnhandledIssuedInvoices_UntilHallettim()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);

        // The refund of an issued invoice is the owner's to answer for; the cancellation of a refused one is not — there is
        // no invoice at GİB for it to contradict.
        var refused = OrderRow(tenant, "refused", number: "1430");
        refused.MarkFailed("1200", "Alıcı hatalı");
        refused.RecordClosure(OrderClosure.Cancelled, Now);
        await SeedAsync(ClosedRow(tenant, "refunded", "4346", OrderClosure.Refunded, Now), refused);

        await using (var db = fixture.CreateContext(tenant))
        {
            var row = Assert.Single((await ClosedAsync(db, tenant)).Items);
            Assert.Equal(("refunded", "4346", OrderClosure.Refunded), (row.OrderId, row.OrderNumber, row.Closure));
            Assert.Equal(("KGA2026000000001", Now), (row.InvoiceNumber, row.NoticedAt));
            Assert.Equal(10_000m, row.Total);

            var handled = await HandleClosureAsync(db, tenant, "refunded");
            Assert.False(handled.Value.ClosureOpen);
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.Empty((await ClosedAsync(db, tenant)).Items);
            Assert.Equal(InvoicingErrors.NoClosureToHandle, (await HandleClosureAsync(db, tenant, "refunded")).Error);
            Assert.Equal(InvoicingErrors.NoClosureToHandle, (await HandleClosureAsync(db, tenant, "refused")).Error);
            Assert.Equal(InvoicingErrors.NotInvoiced, (await HandleClosureAsync(db, tenant, "unknown")).Error);
        }
    }

    [RequiresDockerFact]
    public async Task TheClosedTab_NarrowsByKindPeriodAndNumber()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);

        // 01:30 on the 30th in Istanbul is still the 29th in UTC: the period is the tenant's days.
        var thirtieth = new DateTimeOffset(2026, 9, 29, 22, 30, 0, TimeSpan.Zero);
        await SeedAsync(
            ClosedRow(tenant, "a", "4346", OrderClosure.Refunded, thirtieth),
            ClosedRow(
                tenant,
                "b",
                "1430",
                OrderClosure.Cancelled,
                new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero)
            ),
            ClosedRow(
                tenant,
                "c",
                "4399",
                OrderClosure.PartiallyRefunded,
                new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.Zero)
            )
        );

        await using var db = fixture.CreateContext(tenant);

        // Newest closure first.
        Assert.Equal(["c", "b", "a"], await OrdersOf(new GetClosedOrderInvoicesQuery()));

        Assert.Equal(["b"], await OrdersOf(new GetClosedOrderInvoicesQuery { Closure = OrderClosure.Cancelled }));
        Assert.Equal(["c", "b"], await OrdersOf(new GetClosedOrderInvoicesQuery { From = new DateOnly(2026, 10, 1) }));
        Assert.Equal(["a"], await OrdersOf(new GetClosedOrderInvoicesQuery { To = new DateOnly(2026, 9, 30) }));
        Assert.Equal(
            ["a"],
            await OrdersOf(
                new GetClosedOrderInvoicesQuery { From = new DateOnly(2026, 9, 30), To = new DateOnly(2026, 9, 30) }
            )
        );
        Assert.Empty(
            await OrdersOf(
                new GetClosedOrderInvoicesQuery { From = new DateOnly(2026, 9, 29), To = new DateOnly(2026, 9, 29) }
            )
        );

        // A prefix of the order number, not any part of it: 43 finds 4346 and 4399, never 1430, and 46 finds nothing.
        Assert.Equal(["c", "a"], await OrdersOf(new GetClosedOrderInvoicesQuery { SearchTerm = "43" }));
        Assert.Equal(["c", "a"], await OrdersOf(new GetClosedOrderInvoicesQuery { SearchTerm = "  43 " }));
        Assert.Empty(await OrdersOf(new GetClosedOrderInvoicesQuery { SearchTerm = "46" }));

        Assert.Equal(
            ["a"],
            await OrdersOf(
                new GetClosedOrderInvoicesQuery
                {
                    Closure = OrderClosure.Refunded,
                    SearchTerm = "43",
                    To = new DateOnly(2026, 10, 1),
                }
            )
        );

        async Task<string[]> OrdersOf(GetClosedOrderInvoicesQuery query) =>
            [.. (await ClosedAsync(db, tenant, query)).Items.Select(r => r.OrderId)];
    }

    [RequiresDockerFact]
    public async Task TheClosedTab_ReadsTheRowsThatStandInTheTenantsMode()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);
        await SeedAsync(
            // A demo's invoice is nothing once the tenant invoices for real: its closure is no one's to answer for.
            ClosedRow(tenant, "demo", "1", OrderClosure.Cancelled, Now, InvoicingMode.Simulation),
            // A live invoice is a legal document in every mode.
            ClosedRow(tenant, "live", "2", OrderClosure.Refunded, Now, InvoicingMode.PayFlexLive),
            // The order has both: its real invoice alone stands for it, once.
            ClosedRow(tenant, "both", "3", OrderClosure.Refunded, Now),
            ClosedRow(tenant, "both", "3", OrderClosure.Refunded, Now, InvoicingMode.PayFlexLive)
        );

        await using var db = fixture.CreateContext(tenant);
        var rows = (await ClosedAsync(db, tenant)).Items;

        Assert.Equal(["both", "live"], rows.Select(r => r.OrderId).Order());
    }

    [RequiresDockerFact]
    public async Task KesilemeyenlerNarrowsByStatusPeriodAndNumber()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);

        var thirtieth = new DateTimeOffset(2026, 9, 29, 22, 30, 0, TimeSpan.Zero);
        var refused = OrderRow(tenant, "a", attemptedAt: thirtieth, number: "4346");
        refused.MarkFailed("1200", "Alıcı hatalı");
        await SeedAsync(
            refused,
            Unissuable(tenant, "b", "1430", new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero)),
            Unissuable(tenant, "c", "4399", new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.Zero))
        );

        await using var db = fixture.CreateContext(tenant);

        Assert.Equal(["a", "b", "c"], await OrdersOf(new GetUnresolvedOrderInvoicesQuery()));

        Assert.Equal(["a"], await OrdersOf(new GetUnresolvedOrderInvoicesQuery { Status = InvoiceStatus.Failed }));
        Assert.Equal(
            ["b", "c"],
            await OrdersOf(new GetUnresolvedOrderInvoicesQuery { Status = InvoiceStatus.Unissuable })
        );
        Assert.Equal(
            ["b", "c"],
            await OrdersOf(new GetUnresolvedOrderInvoicesQuery { From = new DateOnly(2026, 10, 1) })
        );
        Assert.Equal(["a"], await OrdersOf(new GetUnresolvedOrderInvoicesQuery { To = new DateOnly(2026, 9, 30) }));
        Assert.Empty(
            await OrdersOf(
                new GetUnresolvedOrderInvoicesQuery { From = new DateOnly(2026, 9, 29), To = new DateOnly(2026, 9, 29) }
            )
        );
        Assert.Equal(["a", "c"], await OrdersOf(new GetUnresolvedOrderInvoicesQuery { SearchTerm = "43" }));
        Assert.Empty(await OrdersOf(new GetUnresolvedOrderInvoicesQuery { SearchTerm = "46" }));
        Assert.Equal(
            ["c"],
            await OrdersOf(new GetUnresolvedOrderInvoicesQuery { Status = InvoiceStatus.Unissuable, SearchTerm = "43" })
        );

        async Task<string[]> OrdersOf(GetUnresolvedOrderInvoicesQuery query) =>
            [
                .. (await new GetUnresolvedOrderInvoicesQueryHandler(db, tenant).Handle(query, CancellationToken.None))
                    .Value.Items.Select(r => r.OrderId)
                    .Order(),
            ];

        static Invoice Unissuable(FakeCurrentUser forTenant, string orderId, string number, DateTimeOffset at) =>
            Invoice.Unissuable(
                InvoiceSource.Order(forTenant.TenantId!.Value, MarketplaceChannel.Ikas, orderId, number),
                InvoicingMode.PayFlexTest,
                InvoiceOrigin.Automatic,
                InvoicingErrors.NothingToInvoice,
                at
            );
    }

    [RequiresDockerFact]
    public async Task Kesilemeyenler_FiltersShowsAndOrdersByTheLastAttempt()
    {
        var tenant = await InvoicingTenantAsync(InvoicingMode.PayFlexTest);

        // The row made first is the one tried last, as after a retry: a retry moves the attempt, not the row's making.
        var retried = new DateTimeOffset(2026, 10, 10, 9, 0, 0, TimeSpan.Zero);
        var older = new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.Zero);
        await SeedAsync(Unissuable("retried", retried));
        await SeedAsync(Unissuable("older", older));

        await using var db = fixture.CreateContext(tenant);
        var handler = new GetUnresolvedOrderInvoicesQueryHandler(db, tenant);

        var all = (await handler.Handle(new GetUnresolvedOrderInvoicesQuery(), CancellationToken.None)).Value.Items;
        Assert.Equal(["retried", "older"], all.Select(r => r.OrderId));
        Assert.Equal([retried, older], all.Select(r => r.At));

        var tenth = new DateOnly(2026, 10, 10);
        var found = (
            await handler.Handle(
                new GetUnresolvedOrderInvoicesQuery { From = tenth, To = tenth },
                CancellationToken.None
            )
        )
            .Value
            .Items;
        Assert.Equal("retried", Assert.Single(found).OrderId);

        Invoice Unissuable(string orderId, DateTimeOffset at) =>
            Invoice.Unissuable(
                InvoiceSource.Order(tenant.TenantId!.Value, MarketplaceChannel.Ikas, orderId, orderId),
                InvoicingMode.PayFlexTest,
                InvoiceOrigin.Automatic,
                InvoicingErrors.NothingToInvoice,
                at
            );
    }

    [Fact]
    public void KesilemeyenlerAsksOnlyForTheStatusesItHolds()
    {
        var validator = new GetUnresolvedOrderInvoicesQueryValidator(new FakeLocalizer());

        foreach (var status in Enum.GetValues<InvoiceStatus>())
        {
            var held = status is InvoiceStatus.Failed or InvoiceStatus.Unissuable;
            Assert.Equal(held, validator.Validate(new GetUnresolvedOrderInvoicesQuery { Status = status }).IsValid);
        }

        Assert.True(validator.Validate(new GetUnresolvedOrderInvoicesQuery()).IsValid);
    }

    [Fact]
    public void BothTabsRefuseABackwardsPeriodAndANumberLongerThanAnyHas()
    {
        var from = new DateOnly(2026, 10, 2);
        var to = new DateOnly(2026, 10, 1);
        var tooLong = new string('4', 65);

        var unresolved = new GetUnresolvedOrderInvoicesQueryValidator(new FakeLocalizer());
        Assert.False(unresolved.Validate(new GetUnresolvedOrderInvoicesQuery { From = from, To = to }).IsValid);
        Assert.False(unresolved.Validate(new GetUnresolvedOrderInvoicesQuery { SearchTerm = tooLong }).IsValid);

        var closed = new GetClosedOrderInvoicesQueryValidator(new FakeLocalizer());
        Assert.False(closed.Validate(new GetClosedOrderInvoicesQuery { From = from, To = to }).IsValid);
        Assert.False(closed.Validate(new GetClosedOrderInvoicesQuery { SearchTerm = tooLong }).IsValid);
        Assert.False(closed.Validate(new GetClosedOrderInvoicesQuery { Closure = (OrderClosure)99 }).IsValid);
        Assert.True(
            closed
                .Validate(new GetClosedOrderInvoicesQuery { Closure = OrderClosure.Refunded, SearchTerm = "43" })
                .IsValid
        );
    }

    // ── A fiş's invoice: the same issuer, another source ──────────────────────────────────────────────────────────

    private const string FisNo = "2026-00042";

    private static readonly InvoiceBuyer CounterBuyer = new(
        "12345678901",
        Title: null,
        "Mehmet",
        "Demir",
        TaxOffice: null,
        "-",
        "-",
        "İstanbul",
        "Türkiye",
        Email: null,
        Phone: null
    );

    /// <summary>A tenant of its own in Tenants — a fiş needs a store, and a store a tenant — with a fiş rung up in it.</summary>
    private async Task<(FakeCurrentUser Tenant, int FisId)> TenantWithAFisAsync(
        InvoicingMode mode = InvoicingMode.Simulation,
        Action<InvoicingSettings>? also = null
    )
    {
        var tenant = await InvoicingTenantAsync(mode, also, on: await TenantAsync());
        var fisId = await FisSeed.BareAsync(fixture, tenant.TenantId!.Value, FisNo, Now);
        _fisler.Add(fisId);
        return (tenant, fisId);
    }

    /// <summary>
    /// The fiş's invoice through the issuer, as whoever knows the sale asks for it: gold's special base at a fifth of
    /// 10.000 TL, sold to a person at the counter — no payment to name, nothing shipped.
    /// </summary>
    private static async Task<Result<Invoice>> IssueSaleAsync(
        ApplicationDbContext db,
        FakeCurrentUser tenant,
        int fisId,
        IIkasClient ikas,
        IPayFlexClient? payFlex = null,
        bool allowLive = false
    )
    {
        var settings = await db.InvoicingSettings.AsNoTracking().SingleAsync();
        var draft = new InvoiceDraft(
            SpecialBasePlan
                .Create(
                    TaxScheme.GoldSpecialBase,
                    10_000m,
                    "TRY",
                    20m,
                    20m,
                    [new InvoicedItem { Name = "Bilezik", Quantity = 1m }]
                )
                .Value,
            CounterBuyer,
            SoldAt: Now,
            Payment: null
        );

        return await Issuer(db, payFlex ?? new FakePayFlex(), ikas, allowLive)
            .IssueAsync(
                settings,
                InvoiceSource.Sale(tenant.TenantId!.Value, fisId, FisNo),
                () => draft,
                InvoiceOrigin.Manual,
                CancellationToken.None
            );
    }

    [RequiresDockerFact]
    public async Task AFis_IsInvoicedOnce_AndItsInvoiceNamesTheFis_NoOrderAndNoCarrier()
    {
        var (tenant, fisId) = await TenantWithAFisAsync();
        var ikas = new FakeIkas();

        await using (var db = fixture.CreateContext(tenant))
        {
            var issued = (await IssueSaleAsync(db, tenant, fisId, ikas)).Value;

            Assert.Equal(InvoiceStatus.Issued, issued.Status);
            Assert.StartsWith("DEMO-2026-", issued.InvoiceNumber);
        }

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueSaleAsync(db, tenant, fisId, ikas)).Error);

        await using var check = fixture.CreateContext(tenant);
        var row = await check.Invoices.SingleAsync();
        Assert.Equal(
            (InvoiceSourceKind.SaleDocument, fisId, FisNo),
            (row.SourceKind, row.SaleDocumentId, row.SourceNumber)
        );
        Assert.Null(row.Channel);
        Assert.Null(row.ExternalOrderId);
        // The tenant ships its online orders with a carrier; nothing was shipped from the counter.
        Assert.False(row.Carrier.IsComplete);
        Assert.Equal(Seller.Title, row.Seller.Title);
    }

    [RequiresDockerFact]
    public async Task AFigureThatRefuses_IsHeardOnlyOfAFisWithNoInvoiceYet()
    {
        var (tenant, fisId) = await TenantWithAFisAsync();
        var refusal = InvoicingErrors.NothingToInvoice;

        await using (var db = fixture.CreateContext(tenant))
        {
            var settings = await db.InvoicingSettings.AsNoTracking().SingleAsync();
            var source = InvoiceSource.Sale(tenant.TenantId!.Value, fisId, FisNo);
            var issuer = Issuer(db, new FakePayFlex(), new FakeIkas());

            var refused = await issuer.IssueAsync(
                settings,
                source,
                () => Result.Failure<InvoiceDraft>(refusal),
                InvoiceOrigin.Manual,
                CancellationToken.None
            );

            Assert.Equal(refusal, refused.Error);
            Assert.Empty(await db.Invoices.ToListAsync());
        }

        // Once it has its invoice, it is told so — whatever its figures would now say.
        await using (var db = fixture.CreateContext(tenant))
            Assert.True((await IssueSaleAsync(db, tenant, fisId, new FakeIkas())).IsSuccess);
        await using (var db = fixture.CreateContext(tenant))
        {
            var settings = await db.InvoicingSettings.AsNoTracking().SingleAsync();
            var source = InvoiceSource.Sale(tenant.TenantId.Value, fisId, FisNo);

            var again = await Issuer(db, new FakePayFlex(), new FakeIkas())
                .IssueAsync(
                    settings,
                    source,
                    () => Result.Failure<InvoiceDraft>(refusal),
                    InvoiceOrigin.Manual,
                    CancellationToken.None
                );

            Assert.Equal(InvoicingErrors.AlreadyInvoiced, again.Error);
        }
    }

    [RequiresDockerFact]
    public async Task ACounterInvoice_GoesOutAsANormalSale_FromTheCounterPrefix()
    {
        var (tenant, fisId) = await TenantWithAFisAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(
                InvoiceStatus.Sent,
                (await IssueSaleAsync(db, tenant, fisId, new FakeIkas(), payFlex)).Value.Status
            );

        var sent = Assert.Single(payFlex.Sent);
        Assert.Equal((InvoiceSourceKind.SaleDocument, "KGA", FisNo), (sent.Source, sent.Prefix, sent.NumberOnInvoice));
        Assert.Null(sent.OnlineSale);
    }

    [RequiresDockerFact]
    public async Task WithoutACounterPrefix_AFisIsRefused_BeforeAnythingIsClaimedOrSent()
    {
        var (tenant, fisId) = await TenantWithAFisAsync(
            InvoicingMode.PayFlexTest,
            s =>
                s.SetPayFlexAccount(
                    Account(PayFlexEnvironment.Test) with
                    {
                        CounterEArchivePrefix = null,
                    },
                    s.PayFlexProtectedPassword!,
                    Now
                )
        );
        var payFlex = new FakePayFlex();

        await using var db = fixture.CreateContext(tenant);
        var refused = await IssueSaleAsync(db, tenant, fisId, new FakeIkas(), payFlex);

        Assert.Equal(InvoicingErrors.PayFlexCounterPrefixMissing, refused.Error);
        Assert.Empty(payFlex.Sent);
        Assert.Empty(await db.Invoices.ToListAsync());
    }

    [RequiresDockerFact]
    public async Task WithoutAnInternetPrefix_AnOrderIsRefused_BeforeAnythingIsClaimedOrSent()
    {
        var tenant = await InvoicingTenantAsync(
            InvoicingMode.PayFlexTest,
            s =>
                s.SetPayFlexAccount(
                    Account(PayFlexEnvironment.Test) with
                    {
                        OnlineEArchivePrefix = null,
                    },
                    s.PayFlexProtectedPassword!,
                    Now
                )
        );
        var payFlex = new FakePayFlex();

        await using var db = fixture.CreateContext(tenant);
        var refused = await IssueAsync(db, tenant, new FakeIkas(Order()), payFlex);

        Assert.Equal(InvoicingErrors.PayFlexOnlinePrefixMissing, refused.Error);
        Assert.Empty(payFlex.Sent);
        Assert.Empty(await db.Invoices.ToListAsync());
    }

    [RequiresDockerFact]
    public async Task ALiveSaleInvoice_IsNeverWrittenToIkas_AndOnceDeliveredIsAskedAfterNoMore()
    {
        var (tenant, fisId) = await TenantWithAFisAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000007", 7, "https://view/7"),
        };
        // No order of this tenant's is known to ikas: asked for one, this fake throws.
        var ikas = new FakeIkas();

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(
                InvoiceStatus.Issued,
                (await IssueSaleAsync(db, tenant, fisId, ikas, payFlex, allowLive: true)).Value.Status
            );

        Assert.Empty(ikas.Recorded);
        await using (var check = fixture.CreateContext(tenant))
            Assert.Null((await check.Invoices.SingleAsync()).ChannelRecordedAt);

        // Delivered is settled, for a fiş: nothing more is owed anywhere, and no turn is taken on its account.
        await using (var db = fixture.CreateContext(DataScope.Platform))
            Assert.DoesNotContain(
                tenant.TenantId!.Value,
                await AutoRun(db, ikas, payFlex).TenantsAsync(CancellationToken.None)
            );
        await TurnAsync(tenant, ikas, payFlex, at: Now.AddHours(2));
        Assert.Equal(0, payFlex.Inquiries);
    }

    [RequiresDockerFact]
    public async Task TheRun_SettlesASaleInvoicePayFlexWasStillDelivering_AndLeavesIkasAlone()
    {
        var (tenant, fisId) = await TenantWithAFisAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas();

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoiceStatus.Sent, (await IssueSaleAsync(db, tenant, fisId, ikas, payFlex)).Value.Status);

        await using (var db = fixture.CreateContext(DataScope.Platform))
            Assert.Contains(
                tenant.TenantId!.Value,
                await AutoRun(db, ikas, payFlex).TenantsAsync(CancellationToken.None)
            );
        await TurnAsync(tenant, ikas, payFlex);

        await using var check = fixture.CreateContext(tenant);
        Assert.Equal(InvoiceStatus.Issued, (await check.Invoices.SingleAsync()).Status);
        Assert.Equal(1, payFlex.Inquiries);
        Assert.Empty(ikas.AskedSince);
        Assert.Empty(ikas.Recorded);
    }

    [RequiresDockerFact]
    public async Task ASaleInvoiceRefusedOnItsWay_IsToldToTheOwner_NamingTheFis()
    {
        var (tenant, fisId) = await TenantWithAFisAsync(InvoicingMode.PayFlexTest);
        var owner = await OwnerAsync(tenant);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas();

        await using (var db = fixture.CreateContext(tenant))
            Assert.Equal(InvoiceStatus.Sent, (await IssueSaleAsync(db, tenant, fisId, ikas, payFlex)).Value.Status);

        payFlex.InquiryAnswer = new PayFlexAnswer(
            PayFlexOutcome.Refused,
            Code: "E10",
            Reason: "Zarf GİB'e iletilemedi"
        );
        await TurnAsync(tenant, ikas, payFlex);

        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.OrderNotInvoiced, told.Type);
        Assert.Contains($"\"saleDocumentId\":{fisId}", told.Payload);
        Assert.Contains($"\"number\":\"{FisNo}\"", told.Payload);
        Assert.DoesNotContain("\"orderId\":\"", told.Payload);
    }

    [RequiresDockerFact]
    public async Task TheListOfOrdersLeftWithoutAnInvoice_HoldsNoFis()
    {
        var (tenant, fisId) = await TenantWithAFisAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı hatalı"),
        };

        await using (var db = fixture.CreateContext(tenant))
        {
            Assert.True((await IssueSaleAsync(db, tenant, fisId, new FakeIkas(), payFlex)).IsFailure);
            Assert.True((await IssueAsync(db, tenant, new FakeIkas(Order()), payFlex)).IsFailure);
        }

        await using var check = fixture.CreateContext(tenant);
        Assert.Equal(2, await check.Invoices.CountAsync(i => i.Status == InvoiceStatus.Failed));
        var listed = (
            await new GetUnresolvedOrderInvoicesQueryHandler(check, tenant).Handle(
                new GetUnresolvedOrderInvoicesQuery(),
                CancellationToken.None
            )
        ).Value;
        Assert.Equal("o-1", Assert.Single(listed.Items).OrderId);
    }
}

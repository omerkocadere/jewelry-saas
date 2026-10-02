using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;
using KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.MarkInvoicedElsewhere;
using KuyumSmart.Application.Marketplace.Invoicing.RefreshOrderInvoice;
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
using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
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
public class OrderInvoiceRequestTests(SqlServerFixture fixture)
{
    private static readonly AesGcmSecretProtector Protector = TestSecretProtector.Instance;

    /// <summary>ikas, as far as invoicing can tell: the orders it is given, what was recorded on them, and what the run asked.</summary>
    private sealed class FakeIkas(params IkasInvoiceSource[] orders) : IIkasClient
    {
        public List<IkasOrderInvoiceRecord> Recorded { get; } = [];

        /// <summary>Every "paid and changed since" the automatic run asked.</summary>
        public List<DateTimeOffset> AskedSince { get; } = [];

        /// <summary>Set to make every read fail with it — ikas down, or the shop's app revoked.</summary>
        public Error? Failing { get; set; }

        /// <summary>Runs as an order is read — what the owner does while a turn is under way.</summary>
        public Func<string, Task>? OnRead { get; set; }

        public async Task<Result<IkasInvoiceSource>> GetInvoiceSourceAsync(IkasCredentials credentials, string orderId, CancellationToken cancellationToken)
        {
            if (OnRead is { } onRead)
                await onRead(orderId);

            if (Failing is { } failing)
                return Result.Failure<IkasInvoiceSource>(failing);

            return orders.FirstOrDefault(o => o.Id == orderId) is { } order
                ? Result.Success(order)
                : Result.Failure<IkasInvoiceSource>(MarketplaceErrors.OrderNotFound);
        }

        public Task<Result> AddOrderInvoiceAsync(IkasCredentials credentials, IkasOrderInvoiceRecord invoice, CancellationToken cancellationToken)
        {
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
                    : Result.Success<IReadOnlyList<IkasOrderChange>>([.. orders.Where(o => o.PaymentStatus == "PAID").Select(Change)])
            );
        }

        public Task<Result<IkasOrderList>> ListOrdersAsync(IkasCredentials credentials, IkasOrderSearch search, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new IkasOrderList([.. orders.Select(Row)], orders.Length, search.Page, search.PageSize, null)));

        /// <summary>The order with the invoices recorded on it — what the live write-back asks before writing.</summary>
        public Task<Result<IkasOrderDetailDto>> GetOrderAsync(IkasCredentials credentials, string orderId, CancellationToken cancellationToken)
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
                                .Select(r => new IkasInvoiceDto(r.InvoiceNumber, r.InvoiceNumber, "INDIVIDUAL", null, true, "KuyumSmart")),
                        ]
                    )
                )
            );
        }

        public Task<Result> VerifyCredentialsAsync(string clientId, string clientSecret, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<IkasOrderCountsDto>> CountOrdersAsync(IkasCredentials credentials, IkasOrderCountSearch search, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(IkasCredentials credentials, string orderId, string invoiceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private static IkasOrderChange Change(IkasInvoiceSource o) =>
            new(o.Id, o.OrderedAt, o.Status, o.PaymentStatus, o.PackageStatus, o.InvoiceCount);

        private static IkasOrderListItemDto Row(IkasInvoiceSource o) =>
            new(o.Id, o.OrderNumber, o.OrderedAt, o.Status, o.PaymentStatus, o.PackageStatus, o.TotalFinalPrice, o.CurrencyCode, "Ayşe Yılmaz", false, o.InvoiceCount, null, null);
    }

    /// <summary>PayFlex, answering what it is told to and counting what it was sent.</summary>
    private sealed class FakePayFlex : IPayFlexClient
    {
        public Result<PayFlexAnswer> SendAnswer { get; set; } = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000001", 42, "https://view/1");

        public Result<PayFlexAnswer> InquiryAnswer { get; set; } = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000001", ViewUrl: "https://view/1");

        public List<PayFlexInvoice> Sent { get; } = [];

        /// <summary>How many times it was asked what became of an invoice.</summary>
        public int Inquiries { get; private set; }

        public Task<Result> VerifyAsync(PayFlexCredentials credentials, string eArchivePrefix, string eInvoicePrefix, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success());

        public Task<Result<string?>> FindEInvoiceMailboxAsync(PayFlexCredentials credentials, string taxNumber, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<string?>(null));

        public Task<Result<PayFlexAnswer>> SendAsync(PayFlexCredentials credentials, PayFlexInvoice invoice, CancellationToken cancellationToken)
        {
            Sent.Add(invoice);
            return Task.FromResult(SendAnswer);
        }

        public Task<Result<PayFlexAnswer>> InquireAsync(PayFlexCredentials credentials, Guid trackNumber, CancellationToken cancellationToken)
        {
            Inquiries++;
            return Task.FromResult(InquiryAnswer);
        }

        public Task<Result<byte[]>> DownloadPdfAsync(PayFlexCredentials credentials, Guid trackNumber, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success("%PDF-1.7 demo"u8.ToArray()));
    }

    /// <summary>A shop with ikas connected and invoicing set up in <paramref name="mode"/> — a PayFlex mode with its account.</summary>
    private async Task<FakeCurrentUser> ShopAsync(
        InvoicingMode mode = InvoicingMode.Simulation,
        Action<InvoicingSettings>? also = null,
        FakeCurrentUser? on = null
    )
    {
        var admin = on ?? FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(admin);

        db.MarketplaceConnections.Add(
            MarketplaceConnection.Create(
                MarketplaceChannel.Ikas,
                "client",
                Protector.Protect("s_secret", MarketplaceConnection.SecretPurpose(admin.TenantId!.Value, MarketplaceChannel.Ikas)),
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

    private static OrderInvoiceIssuer Issuer(
        ApplicationDbContext db,
        IPayFlexClient payFlex,
        IIkasClient ikas,
        bool allowLive = false,
        DateTimeOffset? at = null
    ) =>
        new(
            db,
            payFlex,
            ikas,
            new IkasCredentialsReader(db, Protector),
            Protector,
            new SqlInvoiceLock(db),
            Microsoft.Extensions.Options.Options.Create(new InvoicingOptions { AllowLive = allowLive }),
            new FixedTimeProvider(at ?? Now),
            NullLogger<OrderInvoiceIssuer>.Instance
        );

    /// <summary>The owner's button, confirmed in the shop's mode as the drawer showed it — or in <paramref name="confirmed"/>.</summary>
    private static async Task<Result<OrderInvoiceStateDto>> IssueAsync(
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
        return await new IssueOrderInvoiceCommandHandler(Issuer(db, payFlex ?? new FakePayFlex(), ikas, allowLive), admin)
            .Handle(new IssueOrderInvoiceCommand(orderId, mode), CancellationToken.None);
    }

    private static Task<Result<OrderInvoiceStateDto>> RefreshAsync(
        ApplicationDbContext db,
        FakeCurrentUser admin,
        IIkasClient ikas,
        IPayFlexClient payFlex,
        DateTimeOffset? at = null,
        bool allowLive = false
    ) =>
        new RefreshOrderInvoiceCommandHandler(Issuer(db, payFlex, ikas, allowLive, at), admin).Handle(
            new RefreshOrderInvoiceCommand("o-1"),
            CancellationToken.None
        );

    [RequiresDockerFact]
    public async Task TheDemo_IssuesAtOnce_UnderANumberGibNeverIssues_AndASecondTapIsRefused()
    {
        var admin = await ShopAsync();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
        {
            var issued = (await IssueAsync(db, admin, ikas)).Value;

            Assert.Equal(OrderInvoiceStatus.Issued, issued.Status);
            Assert.Equal(InvoicingMode.Simulation, issued.Mode);
            Assert.StartsWith("DEMO-2026-", issued.InvoiceNumber);
            Assert.Equal(333.33m, issued.Figures.Vat);
            Assert.Equal([8_000m, 1_666.67m], issued.Figures.Lines.Select(l => l.Amount));
        }

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.AlreadyInvoiced, (await IssueAsync(db, admin, ikas)).Error);

        await using var check = fixture.CreateContext(admin);
        var row = await check.OrderInvoices.SingleAsync();
        Assert.Equal(InvoiceOrigin.Manual, row.Origin);
        Assert.Equal("14 Ayar Bileklik", Assert.Single(row.Items).Name);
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
                other.OrderInvoices.Add(
                    OrderInvoice.Claim(
                        new ChannelOrder(admin.TenantId!.Value, MarketplaceChannel.Ikas, "o-1", "1001"),
                        InvoicingMode.Simulation,
                        new InvoiceAttempt(InvoiceKind.EArchive, false, InvoiceOrigin.Automatic, draft.Plan, Seller, Carrier, null, Now)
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
        var admin = await ShopAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(new TenantEntityInterceptor(admin), new OtherTabClaimsFirst(fixture, admin))
            .Options;
        await using (var db = new ApplicationDbContext(options, admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, new FakeIkas(Order()))).Error);

        await using var check = fixture.CreateContext(admin);
        Assert.Equal(InvoiceOrigin.Automatic, (await check.OrderInvoices.SingleAsync()).Origin);
    }

    [RequiresDockerFact]
    public async Task ALiveShop_OnAServerThatIssuesNoLiveInvoices_IssuesNothing_AndWritesNothingToIkas()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.LiveLocked, (await IssueAsync(db, admin, ikas, payFlex, allowLive: false)).Error);

        Assert.Empty(payFlex.Sent);
        Assert.Empty(ikas.Recorded);
        await using var check = fixture.CreateContext(admin);
        Assert.False(await check.OrderInvoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task ASendWithNoAnswer_StaysPending_AndIsAskedAbout_NeverSentAgain()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex { SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable) };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.PayFlexUnavailable, (await IssueAsync(db, admin, ikas, payFlex)).Error);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        Assert.Single(payFlex.Sent);
        await using var check = fixture.CreateContext(admin);
        Assert.Equal(OrderInvoiceStatus.Pending, (await check.OrderInvoices.SingleAsync()).Status);
    }

    [RequiresDockerFact]
    public async Task ARefusal_IsKeptWithoutIdentityNumbers_AndTheOrderIsTriedAgainUnderANewTrackNumber()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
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
            var failed = await db.OrderInvoices.SingleAsync();
            Assert.Equal(OrderInvoiceStatus.Failed, failed.Status);
            Assert.Equal("Alıcı *** eksik", failed.ErrorMessage);
            firstTrack = failed.TrackNumber;
        }

        payFlex.SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000002", 43);
        await using (var db = fixture.CreateContext(admin))
        {
            var retried = (await IssueAsync(db, admin, ikas, payFlex)).Value;
            Assert.Equal(OrderInvoiceStatus.Sent, retried.Status);
            Assert.Equal(2, retried.Attempt);
        }

        Assert.Equal(2, payFlex.Sent.Count);
        Assert.NotEqual(firstTrack, payFlex.Sent[1].TrackNumber);
        Assert.Equal(InvoiceBuyer.UnidentifiedPerson, payFlex.Sent[1].Buyer.IdentityNumber);
    }

    [RequiresDockerFact]
    public async Task ADeliveredTestInvoice_IsNeverRecordedInIkas()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex { SendAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA1", 1, "https://view/1") };
        var ikas = new FakeIkas(Order());

        await using var db = fixture.CreateContext(admin);
        Assert.Equal(OrderInvoiceStatus.Issued, (await IssueAsync(db, admin, ikas, payFlex, allowLive: true)).Value.Status);

        Assert.Empty(ikas.Recorded);
    }

    [RequiresDockerFact]
    public async Task ADeliveredLiveInvoice_IsRecordedOnItsOrderInIkas_WithItsPdf()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexLive);
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000009", 9, "https://view/9"),
            InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000009", ViewUrl: "https://view/9"),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex, allowLive: true)).Value.Status);
        Assert.Empty(ikas.Recorded);

        // Delivered, asked about later: then, and only then, it goes to ikas.
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Issued, (await RefreshAsync(db, admin, ikas, payFlex, allowLive: true)).Value.Status);

        var recorded = Assert.Single(ikas.Recorded);
        Assert.Equal(("o-1", "KGA2026000000009", false), (recorded.OrderId, recorded.InvoiceNumber, recorded.IsCompany));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(recorded.Pdf));
        await using var check = fixture.CreateContext(admin);
        Assert.NotNull((await check.OrderInvoices.SingleAsync()).ChannelRecordedAt);
    }

    [RequiresDockerFact]
    public async Task TheOrderList_ShowsTheShopsInvoicesInItsCurrentModeOnly()
    {
        var admin = await ShopAsync();
        await using (var db = fixture.CreateContext(admin))
            Assert.True((await IssueAsync(db, admin, new FakeIkas(Order()))).IsSuccess);

        await using (var db = fixture.CreateContext(admin))
        {
            var states = await new OrderInvoiceStates(db).ForOrdersAsync(admin.TenantId!.Value, ["o-1", "o-2"], CancellationToken.None);
            Assert.Equal(["o-1"], states.Keys);
        }

        // Moved on to PayFlex's test environment, the demo's invoice is no longer the order's invoice.
        await using (var db = fixture.CreateContext(admin))
        {
            var settings = await db.InvoicingSettings.SingleAsync();
            settings.SetPayFlexAccount(Account(), Protector.Protect("secret", InvoicingSettings.SecretPurpose(admin.TenantId.Value)), Now);
            settings.ChangeMode(InvoicingMode.PayFlexTest);
            await db.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext(admin);
        Assert.Empty(await new OrderInvoiceStates(check).ForOrdersAsync(admin.TenantId.Value, ["o-1"], CancellationToken.None));
    }

    [RequiresDockerFact]
    public async Task DeletingAShop_TakesItsPayFlexPassword_ButKeepsItsInvoices()
    {
        int shopId;
        await using (var db = fixture.CreateContext())
        {
            var shop = new Domain.Tenants.Tenant { Name = "Goldman" };
            db.Tenants.Add(shop);
            await db.SaveChangesAsync();
            shopId = shop.Id;
        }

        var admin = FakeCurrentUser.OnTenant(shopId);
        await using (var db = fixture.CreateContext(admin))
        {
            var settings = Settings();
            settings.SetPayFlexAccount(Account(), Protector.Protect("secret", InvoicingSettings.SecretPurpose(shopId)), Now);
            db.InvoicingSettings.Add(settings);
            var draft = OrderInvoiceDraft.Prepare(Settings(), Order()).Value;
            db.OrderInvoices.Add(
                OrderInvoice.Claim(
                    new ChannelOrder(shopId, MarketplaceChannel.Ikas, "o-1", "1001"),
                    InvoicingMode.Simulation,
                    new InvoiceAttempt(InvoiceKind.EArchive, false, InvoiceOrigin.Manual, draft.Plan, Seller, Carrier, null, Now)
                )
            );
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
        {
            db.Tenants.Remove(await db.Tenants.SingleAsync(t => t.Id == shopId));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        Assert.False(await read.InvoicingSettings.IgnoreQueryFilters().AnyAsync(s => s.TenantId == shopId));
        Assert.True(await read.OrderInvoices.IgnoreQueryFilters().AnyAsync(i => i.TenantId == shopId));
    }

    /// <summary>The bus an open tab would hear the run's notifications on.</summary>
    private sealed class RecordingBus : INotificationEventBus
    {
        public List<NotificationSseEvent> Published { get; } = [];

        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) => throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) => Published.Add(evt);
    }

    private static InvoiceAutoIssueRun AutoRun(
        ApplicationDbContext db,
        IIkasClient ikas,
        IPayFlexClient? payFlex = null,
        AccessLevel access = AccessLevel.Full,
        RecordingBus? bus = null,
        DateTimeOffset? at = null
    ) =>
        new(
            db,
            Issuer(db, payFlex ?? new FakePayFlex(), ikas, at: at),
            new IkasCredentialsReader(db, Protector),
            ikas,
            new FixedSubscription(access, modules: TenantModules.Marketplace),
            new InvoicingNotifier(db, new RoleQueries(db), bus ?? new RecordingBus()),
            new FixedTimeProvider(at ?? Now),
            NullLogger<InvoiceAutoIssueRun>.Instance
        );

    /// <summary>A turn of the automatic run for the shop, on a context of its own as the job's scope would be.</summary>
    private async Task TurnAsync(
        FakeCurrentUser shop,
        IIkasClient ikas,
        IPayFlexClient? payFlex = null,
        RecordingBus? bus = null,
        AccessLevel access = AccessLevel.Full,
        DateTimeOffset? at = null
    )
    {
        await using var db = fixture.CreateContext();
        await AutoRun(db, ikas, payFlex, access, bus, at).RunAsync(shop.TenantId!.Value, CancellationToken.None);
    }

    /// <summary>A shop with a row of its own in Tenants — what a user of it needs.</summary>
    private async Task<FakeCurrentUser> TenantAsync()
    {
        await using var db = fixture.CreateContext();
        var tenant = new Domain.Tenants.Tenant { Name = $"Shop {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return FakeCurrentUser.OnTenant(tenant.Id);
    }

    /// <summary>The shop's owner — a TenantAdmin, who alone invoices — so the run's notifications have someone to reach.</summary>
    private async Task<int> OwnerAsync(FakeCurrentUser shop)
    {
        await using var db = fixture.CreateContext();
        var name = $"own{Guid.NewGuid():N}"[..16];
        var owner = new ApplicationUser
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Email = $"{name}@example.com",
            NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
            TenantId = shop.TenantId,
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

    private async Task<InvoicingSettings> SettingsOfAsync(FakeCurrentUser shop)
    {
        await using var db = fixture.CreateContext(shop);
        return await db.InvoicingSettings.AsNoTracking().SingleAsync();
    }

    private async Task<List<Notification>> NotificationsOfAsync(int ownerId)
    {
        await using var db = fixture.CreateContext();
        return await db.Notifications.IgnoreQueryFilters().Where(n => n.RecipientUserId == ownerId).OrderBy(n => n.Id).ToListAsync();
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
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-2)));
        var ikas = RunOrders();

        await TurnAsync(shop, ikas);
        await TurnAsync(shop, ikas);

        await using var check = fixture.CreateContext(shop);
        var invoice = await check.OrderInvoices.SingleAsync();
        Assert.Equal(("paid-after", InvoiceOrigin.Automatic, OrderInvoiceStatus.Issued), (invoice.ExternalOrderId, invoice.Origin, invoice.Status));
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_LeavesASuspendedShopAlone()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-2)));

        await TurnAsync(shop, RunOrders(), access: AccessLevel.ReadOnly);

        await using var check = fixture.CreateContext(shop);
        Assert.False(await check.OrderInvoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_LeavesAShopThatSwitchedItOff()
    {
        var shop = await ShopAsync();
        var ikas = RunOrders();

        await TurnAsync(shop, ikas);

        Assert.Empty(ikas.AskedSince);
    }

    [RequiresDockerFact]
    public async Task TheRunsShops_AreThoseInvoicingByThemselves_AndThoseWithAnInvoiceUnsettled()
    {
        var automatic = await ShopAsync(also: s => s.SetAutoIssue(true, Now));
        var halted = await ShopAsync(also: s =>
        {
            s.SetAutoIssue(true, Now);
            s.HaltAutoIssue(AutoIssueHalt.Settings, Now);
        });
        var pending = await ShopAsync();
        var liveNotRecorded = await ShopAsync();
        var settled = await ShopAsync();

        await using (var db = fixture.CreateContext())
        {
            db.OrderInvoices.AddRange(
                Claimed(pending, InvoicingMode.PayFlexTest),
                Issued(Claimed(liveNotRecorded, InvoicingMode.PayFlexLive)),
                Issued(Claimed(settled, InvoicingMode.PayFlexTest))
            );
            await db.SaveChangesAsync();
        }

        await using var run = fixture.CreateContext();
        var shops = await AutoRun(run, new FakeIkas()).ShopsAsync(CancellationToken.None);

        Assert.Contains(automatic.TenantId!.Value, shops);
        Assert.Contains(pending.TenantId!.Value, shops);
        Assert.Contains(liveNotRecorded.TenantId!.Value, shops);
        // Halted, it waits for its owner; settled, there is nothing to ask after.
        Assert.DoesNotContain(halted.TenantId!.Value, shops);
        Assert.DoesNotContain(settled.TenantId!.Value, shops);

        static OrderInvoice Claimed(FakeCurrentUser shop, InvoicingMode mode) =>
            OrderInvoice.Claim(
                new ChannelOrder(shop.TenantId!.Value, MarketplaceChannel.Ikas, "o-1", "1001"),
                mode,
                new InvoiceAttempt(
                    InvoiceKind.EArchive,
                    false,
                    InvoiceOrigin.Automatic,
                    SpecialBasePlan.Create(10_000m, "TRY", 20m, []).Value,
                    Seller,
                    Carrier,
                    Account().InstitutionId,
                    // Claimed a while ago: a pending one has had time to arrive, and is due a question.
                    Now.AddHours(-1)
                )
            );

        static OrderInvoice Issued(OrderInvoice invoice)
        {
            invoice.MarkSent("KGA2026000000001", 1, viewUrl: null);
            invoice.MarkIssued(Now, invoiceNumber: null, viewUrl: null);
            return invoice;
        }
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_InvoicesEveryNewOrder_OldestFirst_AndMovesItsCheckpoint()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(
            Order("third", orderedAt: Now.AddHours(-1)),
            Order("first", orderedAt: Now.AddHours(-3)),
            Order("second", orderedAt: Now.AddHours(-2))
        );

        await TurnAsync(shop, ikas);

        await using var check = fixture.CreateContext(shop);
        Assert.Equal(["first", "second", "third"], await check.OrderInvoices.OrderBy(i => i.Id).Select(i => i.ExternalOrderId).ToListAsync());
        Assert.Equal(Now, (await SettingsOfAsync(shop)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task TheAutomaticRun_ReadsFromItsCheckpoint_LessTheOverlap()
    {
        var shop = await ShopAsync(also: s =>
        {
            s.SetAutoIssue(true, Now.AddHours(-3));
            s.AdvanceAutoIssue(Now.AddHours(-1));
        });
        var ikas = new FakeIkas();

        await TurnAsync(shop, ikas);

        Assert.Equal(Now.AddHours(-1) - InvoiceAutoIssueRun.Overlap, Assert.Single(ikas.AskedSince));
    }

    [RequiresDockerFact]
    public async Task PayFlexNotAnswering_EndsTheTurn_AndLeavesTheCheckpointForTheNext()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)), Order("second", orderedAt: Now.AddHours(-2)));
        var payFlex = new FakePayFlex { SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable) };

        await TurnAsync(shop, ikas, payFlex);

        // One call, not one per order — and the one sent is kept pending, to be asked about.
        Assert.Single(payFlex.Sent);
        await using var check = fixture.CreateContext(shop);
        Assert.Equal(OrderInvoiceStatus.Pending, (await check.OrderInvoices.SingleAsync()).Status);
        Assert.Equal(Now.AddHours(-5), (await SettingsOfAsync(shop)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task ARefusedOrder_IsMarked_TheOwnerTold_AndTheTurnGoesOn()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)), await TenantAsync());
        var owner = await OwnerAsync(shop);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)), Order("second", orderedAt: Now.AddHours(-2)));
        var payFlex = new FakePayFlex
        {
            SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1200", Reason: "Alıcı VKN 1234567890 hatalı"),
        };
        var bus = new RecordingBus();

        await TurnAsync(shop, ikas, payFlex, bus);
        await TurnAsync(shop, ikas, payFlex, bus);

        // Each refused once — never tried again by the run — and the owner told once for each.
        Assert.Equal(2, payFlex.Sent.Count);
        await using var check = fixture.CreateContext(shop);
        Assert.All(await check.OrderInvoices.ToListAsync(), i => Assert.Equal(OrderInvoiceStatus.Failed, i.Status));
        var told = await NotificationsOfAsync(owner);
        Assert.Equal(2, told.Count);
        Assert.All(told, n => Assert.Equal(NotificationType.OrderNotInvoiced, n.Type));
        Assert.Contains("\"orderId\":\"first\"", told[0].Payload);
        Assert.DoesNotContain("1234567890", told[0].Payload);
        Assert.Equal(2, bus.Published.Count);
        Assert.Equal(Now, (await SettingsOfAsync(shop)).AutoIssueCheckedUntil);
    }

    [RequiresDockerFact]
    public async Task APayFlexAccountRefused_HaltsTheShop_AndTheOwnerIsToldOnce()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)), await TenantAsync());
        var owner = await OwnerAsync(shop);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)), Order("second", orderedAt: Now.AddHours(-2)));
        var payFlex = new FakePayFlex { SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1375", Reason: "Girdiğiniz bilgiler hatalıdır.") };

        await TurnAsync(shop, ikas, payFlex);
        await TurnAsync(shop, ikas, payFlex);

        // The wrong password is the account's, not the order's: one send, then nothing until the owner fixes it.
        Assert.Single(payFlex.Sent);
        var settings = await SettingsOfAsync(shop);
        Assert.Equal(AutoIssueHalt.PayFlexAccount, settings.AutoIssueHalt);
        Assert.Equal(Now.AddHours(-5), settings.AutoIssueCheckedUntil);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.AutoInvoicingHalted, told.Type);
        // By name: the bell looks the reason up as notification.halt.PayFlexAccount.
        Assert.Contains("\"reason\":\"PayFlexAccount\"", told.Payload);
    }

    [RequiresDockerFact]
    public async Task ARevokedIkasApp_HaltsTheShop_UntilItIsReconnected()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)), on: await TenantAsync());
        var owner = await OwnerAsync(shop);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3))) { Failing = MarketplaceErrors.CredentialsRejected };

        await TurnAsync(shop, ikas);
        await TurnAsync(shop, ikas);

        // Not asked again: every refused call feeds the error rate at which ikas locks the shop's app out.
        Assert.Single(ikas.AskedSince);
        Assert.Equal(AutoIssueHalt.IkasConnection, (await SettingsOfAsync(shop)).AutoIssueHalt);
        Assert.Single(await NotificationsOfAsync(owner));
    }

    [RequiresDockerFact]
    public async Task IkasNotAnswering_EndsTheTurnQuietly()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)), on: await TenantAsync());
        var owner = await OwnerAsync(shop);
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3))) { Failing = MarketplaceErrors.Unavailable };

        await TurnAsync(shop, ikas);
        await TurnAsync(shop, ikas);

        Assert.Equal(2, ikas.AskedSince.Count);
        Assert.Null((await SettingsOfAsync(shop)).AutoIssueHalt);
        Assert.Empty(await NotificationsOfAsync(owner));
    }

    [RequiresDockerFact]
    public async Task AnOrderInAnotherCurrency_IsRecordedAsUnissuable_TheOwnerTold_AndNotTriedAgain()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)), on: await TenantAsync());
        var owner = await OwnerAsync(shop);
        var ikas = new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1)));

        await TurnAsync(shop, ikas);
        await TurnAsync(shop, ikas);

        await using var check = fixture.CreateContext(shop);
        var row = await check.OrderInvoices.SingleAsync();
        Assert.Equal((OrderInvoiceStatus.Unissuable, "Invoicing.Order.UnsupportedCurrency"), (row.Status, row.ErrorCode));
        Assert.Equal([NotificationType.OrderNotInvoiced], (await NotificationsOfAsync(owner)).Select(n => n.Type));
    }

    [RequiresDockerFact]
    public async Task AnOrderInvoicedElsewhere_LeavesTheList_AndOnlyOnce()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        await TurnAsync(shop, new FakeIkas(Order("dollars", currency: "USD", orderedAt: Now.AddHours(-1))));

        await using (var db = fixture.CreateContext(shop))
        {
            Assert.Equal("dollars", Assert.Single((await UnresolvedAsync(db, shop)).Items).OrderId);

            var marked = await MarkElsewhereAsync(db, shop);
            Assert.Equal(OrderInvoiceStatus.InvoicedElsewhere, marked.Value.Status);
        }

        await using (var db = fixture.CreateContext(shop))
        {
            Assert.Empty((await UnresolvedAsync(db, shop)).Items);
            Assert.Equal(InvoicingErrors.NotUnresolved, (await MarkElsewhereAsync(db, shop)).Error);
        }

        static async Task<PaginatedList<UnresolvedOrderInvoiceDto>> UnresolvedAsync(ApplicationDbContext db, FakeCurrentUser shop) =>
            (
                await new GetUnresolvedOrderInvoicesQueryHandler(db, shop).Handle(
                    new GetUnresolvedOrderInvoicesQuery(),
                    CancellationToken.None
                )
            ).Value;

        static Task<Result<OrderInvoiceStateDto>> MarkElsewhereAsync(ApplicationDbContext db, FakeCurrentUser shop) =>
            new MarkOrderInvoicedElsewhereCommandHandler(Issuer(db, new FakePayFlex(), new FakeIkas()), db, shop).Handle(
                new MarkOrderInvoicedElsewhereCommand("dollars"),
                CancellationToken.None
            );
    }

    [RequiresDockerFact]
    public async Task ALiveInvoiceIkasAlreadyHas_IsNotWrittenAgain()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexLive);
        var ikas = new FakeIkas(Order());
        var payFlex = new FakePayFlex();

        await using (var db = fixture.CreateContext(shop))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, shop, ikas, payFlex, allowLive: true)).Value.Status);

        // A write ikas took whose answer never reached us: the invoice is on the order already.
        ikas.Recorded.Add(new IkasOrderInvoiceRecord("o-1", "KGA2026000000001", false, [], null, Guid.Empty));

        await using (var db = fixture.CreateContext(shop))
            Assert.Equal(OrderInvoiceStatus.Issued, (await RefreshAsync(db, shop, ikas, payFlex, allowLive: true)).Value.Status);

        Assert.Single(ikas.Recorded);
        await using var check = fixture.CreateContext(shop);
        Assert.NotNull((await check.OrderInvoices.SingleAsync()).ChannelRecordedAt);
    }

    [RequiresDockerFact]
    public async Task ASentInvoicePayFlexCannotFindLater_StaysSent_AndIsNeverIssuedAgain()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex)).Value.Status);

        // Accepted and numbered: an inquiry that cannot find it — PayFlex slow to file it, another institution asked — is
        // not taken for "never arrived", which would open the order to a second legal invoice.
        payFlex.InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.NotFound, Code: "1008");
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Sent, (await RefreshAsync(db, admin, ikas, payFlex, Now.AddHours(1))).Value.Status);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        Assert.Single(payFlex.Sent);
    }

    [RequiresDockerFact]
    public async Task ALookThatWaitedItsTurn_AsksAboutTheInvoiceAsItNowIs()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();
        var ikas = new FakeIkas(Order());
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex)).Value.Status);

        // This look read it sent; another settled it before this one got its turn.
        await using var looking = fixture.CreateContext(admin);
        var issuer = Issuer(looking, payFlex, ikas);
        var seen = (await issuer.FindAsync(admin.TenantId!.Value, "o-1", InvoicingMode.PayFlexTest, CancellationToken.None))!;
        await using (var other = fixture.CreateContext(admin))
        {
            (await other.OrderInvoices.SingleAsync()).MarkIssued(Now, invoiceNumber: null, viewUrl: null);
            await other.SaveChangesAsync();
        }

        var refreshed = await issuer.RefreshAsync(admin.TenantId.Value, await SettingsOfAsync(admin), seen.Id, CancellationToken.None);

        Assert.Equal(OrderInvoiceStatus.Issued, refreshed.Value.Invoice.Status);
        Assert.Equal(0, payFlex.Inquiries);
    }

    [RequiresDockerFact]
    public async Task AnAttemptSentThroughAnotherInstitution_IsNeverTakenForLost()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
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
                Account() with { InstitutionId = 9999 },
                Protector.Protect("secret", InvoicingSettings.SecretPurpose(admin.TenantId!.Value)),
                Now
            );
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.PayFlexAccountChanged, (await RefreshAsync(db, admin, ikas, payFlex, Now.AddHours(1))).Error);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.InProgress, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        Assert.Equal(0, payFlex.Inquiries);
        Assert.Single(payFlex.Sent);
        await using var check = fixture.CreateContext(admin);
        var row = await check.OrderInvoices.SingleAsync();
        Assert.Equal((OrderInvoiceStatus.Pending, 4242L), (row.Status, row.PayFlexInstitutionId));
    }

    [RequiresDockerFact]
    public async Task AnAttemptPayFlexNeverHeardOf_IsTriedAgain_OnlyOnceItHasHadTimeToArrive()
    {
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex
        {
            SendAnswer = Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexUnavailable),
            InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.NotFound, Code: "1008"),
        };
        var ikas = new FakeIkas(Order());

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(InvoicingErrors.PayFlexUnavailable, (await IssueAsync(db, admin, ikas, payFlex)).Error);

        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Pending, (await RefreshAsync(db, admin, ikas, payFlex, Now.AddMinutes(1))).Value.Status);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Failed, (await RefreshAsync(db, admin, ikas, payFlex, Now.AddMinutes(3))).Value.Status);

        payFlex.SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000002", 43);
        await using (var db = fixture.CreateContext(admin))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, admin, ikas, payFlex)).Value.Status);

        await using var check = fixture.CreateContext(admin);
        Assert.Equal(2, (await check.OrderInvoices.SingleAsync()).Attempt);
    }

    [RequiresDockerFact]
    public async Task AnInvoiceConfirmedInAnotherMode_IsNotIssued()
    {
        // Confirmed as a demo in a drawer opened before another tab moved the shop to PayFlex.
        var admin = await ShopAsync(InvoicingMode.PayFlexTest);
        var payFlex = new FakePayFlex();

        await using var db = fixture.CreateContext(admin);
        var issued = await IssueAsync(db, admin, new FakeIkas(Order()), payFlex, confirmed: InvoicingMode.Simulation);

        Assert.Equal(InvoicingErrors.ModeChanged, issued.Error);
        Assert.Empty(payFlex.Sent);
        Assert.False(await db.OrderInvoices.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task AnOrderRefusedForTheAccount_GoesAgain_OnceTheOwnerHasFixedIt()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest, s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)), Order("second", orderedAt: Now.AddHours(-2)));
        var payFlex = new FakePayFlex { SendAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "1375", Reason: "Girdiğiniz bilgiler hatalıdır.") };

        await TurnAsync(shop, ikas, payFlex);
        Assert.Equal(AutoIssueHalt.PayFlexAccount, (await SettingsOfAsync(shop)).AutoIssueHalt);

        // The owner saves the account again, and PayFlex takes it.
        await using (var db = fixture.CreateContext(shop))
        {
            var settings = await db.InvoicingSettings.SingleAsync();
            settings.SetPayFlexAccount(Account(), Protector.Protect("secret", InvoicingSettings.SecretPurpose(shop.TenantId!.Value)), Now);
            await db.SaveChangesAsync();
        }
        payFlex.SendAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000003", 44);

        await TurnAsync(shop, ikas, payFlex);

        await using var check = fixture.CreateContext(shop);
        var invoices = await check.OrderInvoices.OrderBy(i => i.Id).ToListAsync();
        Assert.Equal(["first", "second"], invoices.Select(i => i.ExternalOrderId));
        Assert.All(invoices, i => Assert.Equal(OrderInvoiceStatus.Sent, i.Status));
        Assert.Equal(2, invoices[0].Attempt);
        Assert.Equal(3, payFlex.Sent.Count);
    }

    [RequiresDockerFact]
    public async Task TheOwnerSwitchingTheRunOff_EndsATurnBeforeItsNextOrder()
    {
        var shop = await ShopAsync(also: s => s.SetAutoIssue(true, Now.AddHours(-5)));
        var ikas = new FakeIkas(Order("first", orderedAt: Now.AddHours(-3)), Order("second", orderedAt: Now.AddHours(-2)));
        ikas.OnRead = async orderId =>
        {
            if (orderId != "first")
                return;
            await using var db = fixture.CreateContext(shop);
            (await db.InvoicingSettings.SingleAsync()).SetAutoIssue(false, Now);
            await db.SaveChangesAsync();
        };

        await TurnAsync(shop, ikas);

        // The order already under way is finished; the next is not begun.
        await using var check = fixture.CreateContext(shop);
        Assert.Equal("first", (await check.OrderInvoices.SingleAsync()).ExternalOrderId);
    }

    [RequiresDockerFact]
    public async Task AnInvoiceRefusedOnItsWay_IsMarked_AndTheOwnerTold()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest, on: await TenantAsync());
        var owner = await OwnerAsync(shop);
        var ikas = new FakeIkas(Order());
        var payFlex = new FakePayFlex();

        await using (var db = fixture.CreateContext(shop))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, shop, ikas, payFlex)).Value.Status);

        payFlex.InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.Refused, Code: "E10", Reason: "Zarf GİB'e iletilemedi");
        await TurnAsync(shop, ikas, payFlex);
        await TurnAsync(shop, ikas, payFlex, at: Now.AddMinutes(10));

        await using var check = fixture.CreateContext(shop);
        Assert.Equal(OrderInvoiceStatus.Failed, (await check.OrderInvoices.SingleAsync()).Status);
        var told = Assert.Single(await NotificationsOfAsync(owner));
        Assert.Equal(NotificationType.OrderNotInvoiced, told.Type);
        Assert.Contains("\"status\":\"Failed\"", told.Payload);
    }

    [RequiresDockerFact]
    public async Task AnUnsettledInvoice_IsAskedEveryTurnForADay_ThenHourly()
    {
        var shop = await ShopAsync(InvoicingMode.PayFlexTest);
        var ikas = new FakeIkas(Order());
        var payFlex = new FakePayFlex { InquiryAnswer = new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000001") };

        await using (var db = fixture.CreateContext(shop))
            Assert.Equal(OrderInvoiceStatus.Sent, (await IssueAsync(db, shop, ikas, payFlex)).Value.Status);

        await TurnAsync(shop, ikas, payFlex);
        await TurnAsync(shop, ikas, payFlex);
        Assert.Equal(1, payFlex.Inquiries);

        await TurnAsync(shop, ikas, payFlex, at: Now.AddMinutes(5));
        Assert.Equal(2, payFlex.Inquiries);

        var later = Now.AddDays(2);
        await TurnAsync(shop, ikas, payFlex, at: later);
        await TurnAsync(shop, ikas, payFlex, at: later.AddMinutes(5));
        Assert.Equal(3, payFlex.Inquiries);

        await TurnAsync(shop, ikas, payFlex, at: later.AddMinutes(61));
        Assert.Equal(4, payFlex.Inquiries);
    }

    [Fact]
    public async Task TheUnresolvedList_RefusesAPageLargerThanItServes()
    {
        var result = await new GetUnresolvedOrderInvoicesQueryValidator(new FakeLocalizer()).ValidateAsync(
            new GetUnresolvedOrderInvoicesQuery { PageSize = QueryParamsBase.MaxPageSize + 1 }
        );

        Assert.False(result.IsValid);
    }
}

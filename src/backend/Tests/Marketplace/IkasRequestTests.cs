using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Ikas.Connect;
using KuyumSmart.Application.Marketplace.Ikas.Disconnect;
using KuyumSmart.Application.Marketplace.Ikas.GetConnection;
using KuyumSmart.Application.Marketplace.Ikas.GetOrderCounts;
using KuyumSmart.Application.Marketplace.Ikas.GetOrders;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Infrastructure.Services.Security;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Tests.Marketplace;

/// <summary>What must hold before anything is sent to ikas: a sane range, a known status, a real secret.</summary>
public class IkasRequestValidationTests
{
    private static readonly GetIkasOrdersQueryValidator Orders = new(new FakeLocalizer());
    private static readonly ConnectIkasCommandValidator Connect = new(new FakeLocalizer());

    private static GetIkasOrdersQuery Range(DateOnly? from, DateOnly? to, string? packageStatus = null) =>
        new()
        {
            From = from,
            To = to,
            PackageStatus = packageStatus,
        };

    [Fact]
    public void LastThreeDays_IsAValidQuery() =>
        Orders
            .TestValidate(Range(new DateOnly(2026, 9, 28), new DateOnly(2026, 9, 30)))
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void AQueryWithoutARange_IsRefused()
    {
        var result = Orders.TestValidate(Range(null, null));

        result.ShouldHaveValidationErrorFor(x => x.From);
        result.ShouldHaveValidationErrorFor(x => x.To);
    }

    [Fact]
    public void ASearch_NeedsNoRange_AndAnyRangeSentWithItIsNotJudged()
    {
        Orders.TestValidate(new GetIkasOrdersQuery { SearchTerm = "4155" }).ShouldNotHaveAnyValidationErrors();
        Orders
            .TestValidate(
                new GetIkasOrdersQuery
                {
                    From = new DateOnly(2026, 9, 30),
                    To = new DateOnly(2026, 9, 1),
                    SearchTerm = "4155",
                }
            )
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ABackwardsRange_IsRefused() =>
        Orders
            .TestValidate(Range(new DateOnly(2026, 9, 30), new DateOnly(2026, 9, 1)))
            .ShouldHaveValidationErrorFor(x => x.To);

    [Fact]
    public void ARangeLongerThanAYear_IsRefused() =>
        Orders
            .TestValidate(Range(new DateOnly(2025, 1, 1), new DateOnly(2026, 9, 30)))
            .ShouldHaveValidationErrorFor(x => x.To);

    [Fact]
    public void AStatusIkasDoesNotHave_IsRefused_ButItsOwnAreFine()
    {
        Orders
            .TestValidate(Range(new DateOnly(2026, 9, 28), new DateOnly(2026, 9, 30), "SHIPPED"))
            .ShouldHaveValidationErrorFor(x => x.PackageStatus);
        Orders
            .TestValidate(Range(new DateOnly(2026, 9, 28), new DateOnly(2026, 9, 30), "DELIVERED"))
            .ShouldNotHaveAnyValidationErrors();
    }

    // ─── the counts beside the period picker ──────────────────────────────────

    private static readonly GetIkasOrderCountsQueryValidator Counts = new(new FakeLocalizer());

    private static DayRange Days(string interval) => DayRange.Parse(interval, null);

    private static GetIkasOrderCountsQuery CountsFor(params DayRange[] periods) => new() { Periods = periods };

    [Fact]
    public void ThePickersFourPeriods_AreAValidCount() =>
        Counts
            .TestValidate(
                CountsFor(
                    Days("2026-10-01/2026-10-01"),
                    Days("2026-09-29/2026-10-01"),
                    Days("2026-09-28/2026-10-04"),
                    Days("2026-10-01/2026-10-31")
                )
            )
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void ACountOfNothing_IsRefused()
    {
        Counts.TestValidate(new GetIkasOrderCountsQuery()).ShouldHaveValidationErrorFor(x => x.Periods);
        Counts.TestValidate(CountsFor()).ShouldHaveValidationErrorFor(x => x.Periods);
    }

    /// <summary>Each period is one alias in a single ikas query; a long list would be a heavy one.</summary>
    [Fact]
    public void MoreThanSixPeriods_AreRefused() =>
        Counts
            .TestValidate(CountsFor([.. Enumerable.Repeat(Days("2026-10-01/2026-10-01"), 7)]))
            .ShouldHaveValidationErrorFor(x => x.Periods);

    /// <summary>Two words are counted from one fetch across every period, so the periods together obey the list's limit.</summary>
    [Fact]
    public void PeriodsSpanningMoreThanAYear_AreRefused() =>
        Counts
            .TestValidate(CountsFor(Days("2025-01-01/2025-01-01"), Days("2026-09-30/2026-09-30")))
            .ShouldHaveValidationErrorFor(x => x.Periods);

    /// <summary>
    /// A day no tenant has orders on is refused where it enters. The calendar's last day has no "day after" to close
    /// the range at, and its first has no Istanbul midnight — either would be a 500 rather than a 400.
    /// </summary>
    [Theory]
    [InlineData("9999-12-31", "9999-12-31")]
    [InlineData("0001-01-01", "0001-01-01")]
    [InlineData("1999-12-31", "2000-01-02")]
    [InlineData("2099-12-30", "2100-01-01")]
    public void ADayOutsideTheTenantsYears_IsRefused(string from, string to)
    {
        var days = Days($"{from}/{to}");

        Assert.False(Orders.TestValidate(Range(days.From, days.To)).IsValid);
        Counts.TestValidate(CountsFor(days)).ShouldHaveValidationErrorFor(x => x.Periods);
    }

    [Theory]
    [InlineData("2000-01-01/2000-01-01")]
    [InlineData("2099-12-31/2099-12-31")]
    public void TheTenantsFirstAndLastDays_AreAsked(string interval)
    {
        var days = Days(interval);

        Orders.TestValidate(Range(days.From, days.To)).ShouldNotHaveAnyValidationErrors();
        Counts.TestValidate(CountsFor(days)).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ACountsStatus_FollowsTheListsRule() =>
        Counts
            .TestValidate(CountsFor(Days("2026-10-01/2026-10-01")) with { PackageStatus = "SHIPPED" })
            .ShouldHaveValidationErrorFor(x => x.PackageStatus);

    [Fact]
    public void ASearchLongerThanAnyOrderHolds_IsRefused() =>
        Orders
            .TestValidate(new GetIkasOrdersQuery { SearchTerm = new string('x', 101) })
            .ShouldHaveValidationErrorFor(x => x.SearchTerm);

    [Fact]
    public void ConnectingNeedsBothTheIdAndTheSecret()
    {
        var result = Connect.TestValidate(new ConnectIkasCommand(" ", ""));

        result.ShouldHaveValidationErrorFor(x => x.ClientId);
        result.ShouldHaveValidationErrorFor(x => x.ClientSecret);
    }

    [Fact]
    public void ConnectingWithNothingAtAll_IsRefused_NotAnError()
    {
        var result = Connect.TestValidate(new ConnectIkasCommand(null!, null!));

        result.ShouldHaveValidationErrorFor(x => x.ClientId);
        result.ShouldHaveValidationErrorFor(x => x.ClientSecret);
    }

    /// <summary>
    /// OAuth writes both in visible ASCII (RFC 6749, appendix A), so an accented letter was mangled on its way from the ikas
    /// panel. Refused here, it costs no failed call at ikas — and a secret of anything else could outgrow its column.
    /// </summary>
    [Fact]
    public void ACredentialWithAnAccentedLetter_IsRefused()
    {
        var result = Connect.TestValidate(new ConnectIkasCommand("client-ı", "s_sécret"));

        result.ShouldHaveValidationErrorFor(x => x.ClientId);
        result.ShouldHaveValidationErrorFor(x => x.ClientSecret);
    }

    /// <summary>The handler trims what is pasted, so the line break a copy brings along is no reason to refuse it.</summary>
    [Fact]
    public void APastedCredential_IsCheckedWithoutItsLineBreak() =>
        Connect.TestValidate(new ConnectIkasCommand(" client-1\n", "s_secret\r\n")).ShouldNotHaveAnyValidationErrors();

    /// <summary>The connection a screen reads names no secret — not even a masked one.</summary>
    [Fact]
    public void TheConnectionDto_CarriesNoSecret() =>
        Assert.DoesNotContain(
            typeof(IkasConnectionDto).GetProperties(),
            p => p.Name.Contains("Secret", StringComparison.OrdinalIgnoreCase)
        );

    [Fact]
    public void TheOpenedCredentials_NeverPrintTheirSecret() =>
        Assert.DoesNotContain("s_secret", new IkasCredentials("client-1", "s_secret", "1:1:1").ToString());
}

/// <summary>
/// Connecting, reading the connection and querying orders against a real database. The secret goes in
/// encrypted and bound to this tenant, is saved only once ikas has accepted it, and comes back out only to call ikas.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class IkasRequestTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 9, 0, 0, TimeSpan.Zero);

    private static readonly AesGcmSecretProtector Protector = TestSecretProtector.Instance;

    /// <summary>ikas, as far as these handlers can tell: records what it was asked, answers what it is told to.</summary>
    private sealed class FakeIkas : IIkasClient
    {
        public Result VerifyAnswer { get; init; } = Result.Success();

        public (string ClientId, string ClientSecret)? Verified { get; private set; }

        public (IkasCredentials Credentials, IkasOrderSearch Search)? Listed { get; private set; }

        public Task<Result> VerifyCredentialsAsync(
            string clientId,
            string clientSecret,
            CancellationToken cancellationToken
        )
        {
            Verified = (clientId, clientSecret);
            return Task.FromResult(VerifyAnswer);
        }

        public Task<Result<IkasOrderList>> ListOrdersAsync(
            IkasCredentials credentials,
            IkasOrderSearch search,
            CancellationToken cancellationToken
        )
        {
            Listed = (credentials, search);
            return Task.FromResult(
                Result.Success(
                    new IkasOrderList(
                        [
                            new IkasOrderListItemDto(
                                "o-1",
                                "3926",
                                Now,
                                "CREATED",
                                "PAID",
                                "CREDIT_CARD",
                                "DELIVERED",
                                1500m,
                                "TRY",
                                "Ayşe Yılmaz",
                                false,
                                0,
                                null,
                                null
                            ),
                        ],
                        totalCount: 41,
                        search.Page,
                        search.PageSize,
                        ScanLimit
                    )
                )
            );
        }

        public IkasOrderCountSearch? Counted { get; private set; }

        /// <summary>What ikas's reading stopped at, for a search broader than what is read — null when it read everything.</summary>
        public int? ScanLimit { get; init; }

        public Task<Result<IkasOrderCountsDto>> CountOrdersAsync(
            IkasCredentials credentials,
            IkasOrderCountSearch search,
            CancellationToken cancellationToken
        )
        {
            Counted = search;
            return Task.FromResult(
                Result.Success(
                    new IkasOrderCountsDto([.. search.Periods.Select((_, i) => new IkasPeriodCountDto((i + 1) * 10))])
                )
            );
        }

        public Task<Result<IkasOrderDetailDto>> GetOrderAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(
            IkasCredentials credentials,
            string orderId,
            string invoiceId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IkasInvoiceSource>> GetInvoiceSourceAsync(
            IkasCredentials credentials,
            string orderId,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result> AddOrderInvoiceAsync(
            IkasCredentials credentials,
            IkasOrderInvoiceRecord invoice,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<IkasOrderChange>>> ListPaidOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<IkasOrderClosureSnapshot>>> ListOrdersChangedSinceAsync(
            IkasCredentials credentials,
            DateTimeOffset since,
            CancellationToken cancellationToken
        ) => Task.FromResult(Result.Success<IReadOnlyList<IkasOrderClosureSnapshot>>([]));
    }

    private async Task<Result<IkasConnectionDto>> ConnectAsync(
        FakeCurrentUser admin,
        FakeIkas ikas,
        string secret = "s_secret"
    )
    {
        await using var db = fixture.CreateContext(admin);
        return await new ConnectIkasCommandHandler(db, admin, ikas, Protector, new FixedTimeProvider(Now)).Handle(
            new ConnectIkasCommand(" client-1 ", secret),
            CancellationToken.None
        );
    }

    /// <summary>The order panel's sync, stopped when ikas refused the old connection, reads again with the new one.</summary>
    [RequiresDockerFact]
    public async Task ConnectingAgain_RestartsTheOrderPanelsStoppedSync()
    {
        var admin = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(admin))
        {
            var tracking = OrderTrackingSettings.Start(Now.AddDays(-30));
            tracking.ConnectionRefused(Now.AddHours(-1));
            db.OrderTrackingSettings.Add(tracking);
            await db.SaveChangesAsync();
        }

        Assert.True((await ConnectAsync(admin, new FakeIkas())).IsSuccess);

        await using var check = fixture.CreateContext(admin);
        Assert.Null((await check.OrderTrackingSettings.SingleAsync()).ConnectionRefusedAt);
    }

    [RequiresDockerFact]
    public async Task CredentialsIkasRefuses_AreNeverSaved()
    {
        var admin = FakeCurrentUser.ATenant();

        var result = await ConnectAsync(
            admin,
            new FakeIkas { VerifyAnswer = Result.Failure(MarketplaceErrors.InvalidCredentials) }
        );

        Assert.Equal(MarketplaceErrors.InvalidCredentials, result.Error);
        await using var db = fixture.CreateContext(admin);
        Assert.False(await db.MarketplaceConnections.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task AcceptedCredentials_AreSavedEncrypted_AndBoundToTheTenant()
    {
        var admin = FakeCurrentUser.ATenant();
        var ikas = new FakeIkas();

        var result = await ConnectAsync(admin, ikas, secret: "s_secret\r\n");

        Assert.True(result.Value.IsConnected);
        Assert.Equal(("client-1", "s_secret"), ikas.Verified); // both trimmed, as pasted from the ikas panel
        await using var db = fixture.CreateContext(admin);
        var row = await db.MarketplaceConnections.SingleAsync();
        Assert.Equal("client-1", row.ClientId);
        Assert.Equal(Now, row.VerifiedAt);
        Assert.DoesNotContain("s_secret", row.ProtectedClientSecret);
        Assert.True(
            Protector.TryUnprotect(
                row.ProtectedClientSecret,
                MarketplaceConnection.SecretPurpose(admin.TenantId!.Value, MarketplaceChannel.Ikas),
                out var secret
            )
        );
        Assert.Equal("s_secret", secret);
    }

    [RequiresDockerFact]
    public async Task Reconnecting_ReplacesTheCredentials_RatherThanAddingASecondConnection()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());

        await ConnectAsync(admin, new FakeIkas(), secret: "s_rotated");

        await using var db = fixture.CreateContext(admin);
        var row = await db.MarketplaceConnections.SingleAsync();
        Protector.TryUnprotect(
            row.ProtectedClientSecret,
            MarketplaceConnection.SecretPurpose(admin.TenantId!.Value, MarketplaceChannel.Ikas),
            out var secret
        );
        Assert.Equal("s_rotated", secret);
    }

    /// <summary>Plays the other tab: connects the same tenant in the instant between this handler's read and its insert.</summary>
    private sealed class OtherTabConnectsFirst(SqlServerFixture fixture, FakeCurrentUser admin) : SaveChangesInterceptor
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
                other.MarketplaceConnections.Add(
                    MarketplaceConnection.Create(MarketplaceChannel.Ikas, "client-other-tab", "v1.other", Now)
                );
                await other.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }

    [RequiresDockerFact]
    public async Task TwoTabsConnectingAtOnce_EndWithOneConnection_TheLastOne_NotAnError()
    {
        var admin = FakeCurrentUser.ATenant();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(
                new TenantEntityInterceptor(TestDataScope.Of(admin)),
                new OtherTabConnectsFirst(fixture, admin)
            )
            .Options;
        await using var db = new ApplicationDbContext(options, TestDataScope.Of(admin));

        var result = await new ConnectIkasCommandHandler(
            db,
            admin,
            new FakeIkas(),
            Protector,
            new FixedTimeProvider(Now)
        ).Handle(new ConnectIkasCommand("client-1", "s_secret"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        await using var check = fixture.CreateContext(admin);
        var row = await check.MarketplaceConnections.SingleAsync();
        Assert.Equal("client-1", row.ClientId);
    }

    /// <summary>Plays the other tab: disconnects the tenant in the instant between this handler's read and its update.</summary>
    private sealed class OtherTabDisconnectsFirst(SqlServerFixture fixture, FakeCurrentUser admin)
        : SaveChangesInterceptor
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
                await new DisconnectIkasCommandHandler(other).Handle(new DisconnectIkasCommand(), cancellationToken);
            }

            return result;
        }
    }

    /// <summary>
    /// Replacing the credentials while another tab disconnects the store finds no row to update. That is a race, not a
    /// fault: the connect is as verified as ever and lands as a fresh connection — never a 500.
    /// </summary>
    [RequiresDockerFact]
    public async Task ReconnectingWhileAnotherTabDisconnects_EndsConnected_NotAnError()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .AddInterceptors(
                new TenantEntityInterceptor(TestDataScope.Of(admin)),
                new OtherTabDisconnectsFirst(fixture, admin)
            )
            .Options;
        await using var db = new ApplicationDbContext(options, TestDataScope.Of(admin));

        var result = await new ConnectIkasCommandHandler(
            db,
            admin,
            new FakeIkas(),
            Protector,
            new FixedTimeProvider(Now)
        ).Handle(new ConnectIkasCommand("client-2", "s_rotated"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        await using var check = fixture.CreateContext(admin);
        var row = await check.MarketplaceConnections.SingleAsync();
        Assert.Equal("client-2", row.ClientId);
    }

    [RequiresDockerFact]
    public async Task DeletingATenant_TakesItsIkasCredentialsWithIt()
    {
        // The one thing kept about a tenant's ikas store is a third party's secret, and a tenant that is gone has no
        // use for it — the same way its TVs are taken down with it.
        int tenantId;
        await using (var db = fixture.CreateContext())
        {
            var tenant = new Domain.Tenants.Tenant { Name = "Goldman" };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var admin = FakeCurrentUser.OnTenant(tenantId);
        Assert.True((await ConnectAsync(admin, new FakeIkas())).IsSuccess);

        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
        {
            db.Tenants.Remove(await db.Tenants.SingleAsync(t => t.Id == tenantId));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        Assert.False(await read.MarketplaceConnections.IgnoreQueryFilters().AnyAsync(c => c.TenantId == tenantId));
    }

    [RequiresDockerFact]
    public async Task ATenantThatNeverConnected_IsToldSo()
    {
        var admin = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(admin);

        var result = await new GetIkasConnectionQueryHandler(new IkasCredentialsReader(db, Protector), admin).Handle(
            new GetIkasConnectionQuery(),
            CancellationToken.None
        );

        Assert.Equal(IkasConnectionDto.None, result.Value);
    }

    [RequiresDockerFact]
    public async Task ASecretThisServerCannotOpen_AsksForAReconnect()
    {
        var admin = FakeCurrentUser.ATenant();
        await using (var seed = fixture.CreateContext(admin))
        {
            // Written under another environment's key — a test database restored from production.
            seed.MarketplaceConnections.Add(
                MarketplaceConnection.Create(
                    MarketplaceChannel.Ikas,
                    "client-1",
                    "v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
                    Now
                )
            );
            await seed.SaveChangesAsync();
        }

        await using var db = fixture.CreateContext(admin);
        var connection = (
            await new GetIkasConnectionQueryHandler(new IkasCredentialsReader(db, Protector), admin).Handle(
                new GetIkasConnectionQuery(),
                CancellationToken.None
            )
        ).Value;
        var orders = await new GetIkasOrdersQueryHandler(
            new IkasCredentialsReader(db, Protector),
            new FakeIkas(),
            new OrderInvoiceStates(db),
            admin
        ).Handle(
            new GetIkasOrdersQuery { From = new DateOnly(2026, 9, 28), To = new DateOnly(2026, 9, 30) },
            CancellationToken.None
        );

        Assert.True(connection is { IsConnected: true, RequiresReconnect: true });
        Assert.Equal(MarketplaceErrors.CredentialsUnreadable, orders.Error);
    }

    [RequiresDockerFact]
    public async Task QueryingBeforeConnecting_IsNotConnected()
    {
        var admin = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(admin);

        var result = await new GetIkasOrdersQueryHandler(
            new IkasCredentialsReader(db, Protector),
            new FakeIkas(),
            new OrderInvoiceStates(db),
            admin
        ).Handle(
            new GetIkasOrdersQuery { From = new DateOnly(2026, 9, 28), To = new DateOnly(2026, 9, 30) },
            CancellationToken.None
        );

        Assert.Equal(MarketplaceErrors.NotConnected, result.Error);
    }

    /// <summary>The picked days are the tenant's days: they open and close at Istanbul midnight, the last one included.</summary>
    [RequiresDockerFact]
    public async Task AQuery_AsksIkasForTheTenantsDays_AndPagesAsIkasCounted()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());
        var ikas = new FakeIkas();

        await using var db = fixture.CreateContext(admin);
        var result = await new GetIkasOrdersQueryHandler(
            new IkasCredentialsReader(db, Protector),
            ikas,
            new OrderInvoiceStates(db),
            admin
        ).Handle(
            new GetIkasOrdersQuery
            {
                From = new DateOnly(2026, 9, 28),
                To = new DateOnly(2026, 9, 30),
                PackageStatus = "DELIVERED",
                PageNumber = 2,
                PageSize = 20,
            },
            CancellationToken.None
        );

        var (credentials, search) = Assert.NotNull(ikas.Listed);
        Assert.Equal("s_secret", credentials.ClientSecret);
        Assert.NotNull(search.Period);
        var period = search.Period;
        Assert.Equal(new DateTimeOffset(2026, 9, 27, 21, 0, 0, TimeSpan.Zero), period.From.ToUniversalTime());
        Assert.Equal(new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero), period.To.ToUniversalTime());
        Assert.Equal(("DELIVERED", null, 2, 20), (search.PackageStatus, search.Search, search.Page, search.PageSize));
        Assert.Equal((41, 2, 3), (result.Value.TotalCount, result.Value.PageNumber, result.Value.TotalPages));
        Assert.Null(result.Value.SearchScanLimit);
    }

    /// <summary>
    /// A search looks for an order, whenever it was placed: every day is searched, and no days need to be sent — the
    /// owner typed 4155 with "Son 3 gün" picked and got nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASearch_ReadsEveryDay_WhateverTheDaysSay()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());
        var ikas = new FakeIkas();

        await using var db = fixture.CreateContext(admin);
        var handler = new GetIkasOrdersQueryHandler(
            new IkasCredentialsReader(db, Protector),
            ikas,
            new OrderInvoiceStates(db),
            admin
        );

        var withDays = new GetIkasOrdersQuery
        {
            From = new DateOnly(2026, 9, 28),
            To = new DateOnly(2026, 9, 30),
            SearchTerm = " 3926 ",
        };
        Assert.True((await handler.Handle(withDays, CancellationToken.None)).IsSuccess);
        var (_, search) = Assert.NotNull(ikas.Listed);
        Assert.Null(search.Period);
        // As typed: the client folds and splits it (IkasSearchText), so nothing here second-guesses it.
        Assert.Equal(" 3926 ", search.Search);
    }

    /// <summary>Where ikas's reading stopped reaches the screen with the page it limits.</summary>
    [RequiresDockerFact]
    public async Task ASearchBroaderThanWhatIsRead_ReachesTheScreen()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());

        await using var db = fixture.CreateContext(admin);
        var result = await new GetIkasOrdersQueryHandler(
            new IkasCredentialsReader(db, Protector),
            new FakeIkas { ScanLimit = 200 },
            new OrderInvoiceStates(db),
            admin
        ).Handle(
            new GetIkasOrdersQuery
            {
                From = new DateOnly(2026, 9, 28),
                To = new DateOnly(2026, 9, 30),
                SearchTerm = "ayşe yılmaz",
            },
            CancellationToken.None
        );

        Assert.Equal(200, result.Value.SearchScanLimit);
    }

    /// <summary>Each period is the tenant's days, as a list question would be — and the counts come back in its order.</summary>
    [RequiresDockerFact]
    public async Task Counting_AsksIkasForTheTenantsDays_PeriodByPeriod()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());
        var ikas = new FakeIkas();

        await using var db = fixture.CreateContext(admin);
        var result = await new GetIkasOrderCountsQueryHandler(
            new IkasCredentialsReader(db, Protector),
            ikas,
            admin
        ).Handle(
            new GetIkasOrderCountsQuery
            {
                Periods =
                [
                    DayRange.Parse("2026-09-30/2026-09-30", null),
                    DayRange.Parse("2026-09-28/2026-09-30", null),
                ],
                PackageStatus = "DELIVERED",
            },
            CancellationToken.None
        );

        var counted = ikas.Counted;
        Assert.NotNull(counted);
        Assert.Equal(
            [
                new IkasOrderPeriod(
                    new DateTimeOffset(2026, 9, 29, 21, 0, 0, TimeSpan.Zero),
                    new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero)
                ),
                new IkasOrderPeriod(
                    new DateTimeOffset(2026, 9, 27, 21, 0, 0, TimeSpan.Zero),
                    new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero)
                ),
            ],
            counted.Periods
        );
        Assert.Equal("DELIVERED", counted.PackageStatus);
        Assert.Equal([new(10), new(20)], result.Value.Periods);
    }

    [RequiresDockerFact]
    public async Task Disconnecting_ForgetsTheCredentials()
    {
        var admin = FakeCurrentUser.ATenant();
        await ConnectAsync(admin, new FakeIkas());

        await using (var db = fixture.CreateContext(admin))
            Assert.True(
                (
                    await new DisconnectIkasCommandHandler(db).Handle(
                        new DisconnectIkasCommand(),
                        CancellationToken.None
                    )
                ).IsSuccess
            );

        await using var check = fixture.CreateContext(admin);
        Assert.False(await check.MarketplaceConnections.AnyAsync());
    }

    /// <summary>One tenant's connection is invisible to another's session.</summary>
    [RequiresDockerFact]
    public async Task AnotherTenant_NeverSeesThisTenantsConnection()
    {
        var ours = FakeCurrentUser.ATenant();
        await ConnectAsync(ours, new FakeIkas());
        var theirs = FakeCurrentUser.ATenant();

        await using var db = fixture.CreateContext(theirs);
        var result = await new GetIkasConnectionQueryHandler(new IkasCredentialsReader(db, Protector), theirs).Handle(
            new GetIkasConnectionQuery(),
            CancellationToken.None
        );

        Assert.False(result.Value.IsConnected);
    }
}

using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.InventoryStocks.CancelQrScan;
using KuyumSmart.Application.InventoryStocks.FinalizeQrScan;
using KuyumSmart.Application.InventoryStocks.GetQrScanLive;
using KuyumSmart.Application.InventoryStocks.JoinQrScan;
using KuyumSmart.Application.InventoryStocks.RegisterQrScanItem;
using KuyumSmart.Application.InventoryStocks.StartQrScan;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetInvoicePulse;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A tenant-scoped request is refused for a caller who stands in no tenant before its handler runs, the
/// platform admin included — unless the request opened itself to one.
/// </summary>
/// <remarks>
/// This is the guarantee behind every <c>currentUser.TenantId!.Value</c> in a handler, and behind every
/// handler whose only isolation is the global tenant filter: with no <c>TenantId</c> the first throws and
/// the second reads no tenant's rows and answers as if the tenant had none.
/// </remarks>
public class TenantValidationBehaviourTests
{
    /// <summary>A request that runs inside one tenant.</summary>
    private sealed record InATenant : IQuery<int>, ITenantScoped;

    /// <summary>The same, as a command — whose answer is the plain <see cref="Result"/>.</summary>
    private sealed record ChangeInATenant : ICommand, ITenantScoped;

    /// <summary>A tenant's request that also answers the platform admin: a report, a product list.</summary>
    private sealed record AlsoThePlatforms : IQuery<int>, ITenantScoped, IOpenToSuperAdmin;

    /// <summary>A request that belongs to no tenant at all.</summary>
    private sealed record Plain : IQuery<int>;

    /// <summary>A tenant role whose session names no tenant — a broken account, not a platform admin.</summary>
    private static FakeCurrentUser AUserWithNoTenant() => new() { TenantId = null };

    /// <summary>The handler at the end of the pipeline: answers 7, and says whether it ran.</summary>
    private sealed class Handler
    {
        public bool Ran { get; private set; }

        public Task<TResponse> Handle<TResponse>(TResponse answer)
        {
            Ran = true;
            return Task.FromResult(answer);
        }
    }

    private static Task<Result<TValue>> SendAsync<TRequest, TValue>(
        TRequest request,
        FakeCurrentUser caller,
        Handler handler,
        TValue answer
    )
        where TRequest : IQuery<TValue> =>
        new TenantValidationBehaviour<TRequest, Result<TValue>>(caller).Handle(
            request,
            _ => handler.Handle(Result.Success(answer)),
            CancellationToken.None
        );

    private static Task<Result<int>> SendAsync<TRequest>(TRequest request, FakeCurrentUser caller, Handler handler)
        where TRequest : IQuery<int> => SendAsync(request, caller, handler, 7);

    private static void AssertRefused(IOperationResult result, Handler handler)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(TenantErrors.MissingContext, result.Error);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.False(handler.Ran);
    }

    [Fact]
    public async Task ATenantsUser_IsAnswered()
    {
        var handler = new Handler();

        var result = await SendAsync(new InATenant(), FakeCurrentUser.OnTenant(7), handler);

        Assert.Equal(7, result.Value);
        Assert.True(handler.Ran);
    }

    /// <summary>
    /// The case the guarantee exists for. A platform admin has no <c>TenantId</c>; the handler behind this
    /// request would read <c>TenantId!.Value</c> and throw, or carry on with the tenant filter open.
    /// </summary>
    [Fact]
    public async Task APlatformAdmin_WhoStandsInNoTenant_IsRefused_AndTheHandlerNeverRuns()
    {
        var handler = new Handler();

        var result = await SendAsync(new InATenant(), FakeCurrentUser.SuperAdmin(), handler);

        AssertRefused(result, handler);
    }

    [Fact]
    public async Task AUserWithNoTenant_IsRefused_AndTheHandlerNeverRuns()
    {
        var handler = new Handler();

        var result = await SendAsync(new InATenant(), AUserWithNoTenant(), handler);

        AssertRefused(result, handler);
    }

    /// <summary>The refusal is built for the response type in hand: a command's is not a <c>Result&lt;T&gt;</c>.</summary>
    [Fact]
    public async Task ACommand_IsRefusedTheSameWay()
    {
        var handler = new Handler();

        var result = await new TenantValidationBehaviour<ChangeInATenant, Result>(FakeCurrentUser.SuperAdmin()).Handle(
            new ChangeInATenant(),
            _ => handler.Handle(Result.Success()),
            CancellationToken.None
        );

        AssertRefused(result, handler);
    }

    /// <summary>
    /// Impersonating, a platform admin's session is the tenant user's: it carries that tenant and no SuperAdmin
    /// role. Nothing here is opened for them — they stand in a tenant, and that is all the request asks.
    /// </summary>
    [Fact]
    public async Task AnImpersonatingPlatformAdmin_StandsInTheTenant_AndIsAnswered()
    {
        var handler = new Handler();
        var impersonating = new FakeCurrentUser { TenantId = 7, ImpersonatorId = 99 };

        var result = await SendAsync(new InATenant(), impersonating, handler);

        Assert.Equal(7, result.Value);
        Assert.True(handler.Ran);
    }

    [Fact]
    public async Task ARequestOpenToThePlatformAdmin_AnswersOneWhoStandsInNoTenant()
    {
        var handler = new Handler();

        var result = await SendAsync(new AlsoThePlatforms(), FakeCurrentUser.SuperAdmin(), handler);

        Assert.Equal(7, result.Value);
        Assert.True(handler.Ran);
    }

    /// <summary>The marker opens a request to the platform admin, not to anyone who turns up without a
    /// tenant.</summary>
    [Fact]
    public async Task ARequestOpenToThePlatformAdmin_StillRefusesAUserWithNoTenant()
    {
        var handler = new Handler();

        var result = await SendAsync(new AlsoThePlatforms(), AUserWithNoTenant(), handler);

        AssertRefused(result, handler);
    }

    [Fact]
    public async Task ARequestThatBelongsToNoTenant_GoesStraightThrough()
    {
        var handler = new Handler();

        var result = await SendAsync(new Plain(), AUserWithNoTenant(), handler);

        Assert.Equal(7, result.Value);
        Assert.True(handler.Ran);
    }

    /// <summary>
    /// The one that was a 500. The endpoint admits a platform admin with the reports beside it, but the pulse
    /// is read in a tenant's invoicing mode, and its handler opens on that tenant's id. The handler carries no
    /// guard of its own any more: this is where it is refused.
    /// </summary>
    [Fact]
    public async Task TheInvoicePulse_IsRefusedForAPlatformAdmin_BeforeItsHandlerRuns()
    {
        var handler = new Handler();

        var result = await SendAsync(
            new GetInvoicePulseQuery(),
            FakeCurrentUser.SuperAdmin(),
            handler,
            new InvoicePulseDto()
        );

        AssertRefused(result, handler);
    }

    /// <summary>
    /// Requests an endpoint lets a platform admin reach, and that stay closed to one all the same. The pulse
    /// has no mode to read without a tenant. A stocktake writes a tenant's rows: started by a caller with no tenant
    /// its header belonged to no tenant, and joining one put that caller's reads into another tenant's count.
    /// </summary>
    [Theory]
    [InlineData(typeof(GetInvoicePulseQuery))]
    [InlineData(typeof(StartQrScanCommand))]
    [InlineData(typeof(JoinQrScanCommand))]
    [InlineData(typeof(RegisterQrScanItemCommand))]
    [InlineData(typeof(GetQrScanLiveQuery))]
    [InlineData(typeof(FinalizeQrScanCommand))]
    [InlineData(typeof(CancelQrScanCommand))]
    public void WhatCannotBeAnsweredWithoutATenant_IsNotOpenToThePlatformAdmin(Type request)
    {
        Assert.True(typeof(ITenantScoped).IsAssignableFrom(request), $"{request.Name} is not tenant-scoped.");
        Assert.False(
            typeof(IOpenToSuperAdmin).IsAssignableFrom(request),
            $"{request.Name} must not answer a caller who stands in no tenant."
        );
    }

    /// <summary>
    /// Every request a platform admin may send without standing in a tenant, by name. Each handler behind one
    /// has to say what "no tenant" means, so the list changes only when someone decides it should — a new
    /// tenant-scoped request is closed without anyone remembering to close it.
    /// </summary>
    [Fact]
    public void OnlyTheseRequests_AnswerAPlatformAdminWhoStandsInNoTenant()
    {
        string[] expected =
        [
            // The platform's own reading of every tenant at once: the dashboard's reports, the product list, its
            // trash and its export, the store and seller pickers that filter them, the render library.
            "GetProfitReportQuery",
            "GetSalesReportQuery",
            "GetSoldItemsQuery",
            "GetTenantReportQuery",
            "GetProductsQuery",
            "GetDeletedProductsQuery",
            "GetProductsExportQuery",
            "GetStoresQuery",
            "GetStoreByIdQuery",
            "SearchUsersQuery",
            "GetTenantCategorySettingsQuery",
            "GetAiStudioLibraryQuery",
            "DownloadAiStudioAssetQuery",
            // A product and its trash, by the ids handed in: the row's own tenant is the boundary, and the
            // one that takes no id — emptying a trash — has the platform admin name the tenant.
            "GetProductByIdQuery",
            "DeleteProductCommand",
            "BulkDeleteProductsCommand",
            "RestoreProductCommand",
            "BulkPermanentDeleteProductsCommand",
            "EmptyTrashCommand",
            // The tenant is named on the request for a platform admin; a tenant's own user reads their own.
            "GetCreditLedgerQuery",
            "GetSubscriptionByTenantQuery",
            "GetUsageQuery",
            "GetUsersByTenantQuery",
            // The caller's own session: who they are, and the settings the shell falls back to without a tenant.
            "GetUserProfileQuery",
            "GetTenantSettingsQuery",
        ];

        var open = typeof(IOpenToSuperAdmin)
            .Assembly.GetTypes()
            .Where(type => !type.IsInterface && typeof(IOpenToSuperAdmin).IsAssignableFrom(type))
            .ToList();

        Assert.Equal(
            expected.Order(StringComparer.Ordinal),
            open.Select(type => type.Name).Order(StringComparer.Ordinal)
        );

        // The marker opens a tenant-scoped request; on any other there is nothing for it to open.
        Assert.All(open, type => Assert.True(typeof(ITenantScoped).IsAssignableFrom(type), type.Name));
    }
}

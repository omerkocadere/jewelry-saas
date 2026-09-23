using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Application.AiStudio.Credits.CreditPackages.Get;
using KuyumSmart.Application.AiStudio.Credits.GetBalance;
using KuyumSmart.Application.AiStudio.Credits.GetLedger;
using KuyumSmart.Application.AiStudio.Credits.Grant;
using KuyumSmart.Application.AiStudio.Credits.Purchase;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio prepaid credit wallet: read-only package catalog, manual purchase recording, SuperAdmin gifts,
/// and per-tenant balance + ledger views. Packages are seeded, not managed here — there is no write endpoint
/// for them.
/// </summary>
public sealed class AiStudioCredits : IEndpointGroup
{
    public static string? RoutePrefix => "/api/ai-studio/credits";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== Any authenticated user =====
        var anyAuth = groupBuilder.MapGroup(string.Empty).RequireAuthorization();

        // Package catalog (read-only; packages are seeded, not managed via UI)
        anyAuth.MapGet(GetPackages, "packages").Produces<IReadOnlyList<CreditPackageDto>>(StatusCodes.Status200OK);

        // ===== SuperAdmin only =====
        var superAdmin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        // Manual purchase recording — invoked from subscription-view
        superAdmin
            .MapPost(CreatePurchase, "purchases")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Gift credits (no money) — the "give a gift" action next to purchase on the same screen
        superAdmin
            .MapPost(CreateGrant, "grants")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ===== Store-management roles (TenantAdmin + StockOfficer) or SuperAdmin =====
        // Balance must be readable by everyone who can render: the whole /api/ai-studio group runs under
        // CanManageStorePolicy, and the create page shows the wallet next to the cost preview — a narrower
        // policy here would 403 a StockOfficer and break the page. The handler pins non-SuperAdmins to their
        // own tenant, so the wider role set can never read a foreign wallet.
        var storeManagers = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.CanManageStoreOrSuperAdminPolicy);

        storeManagers.MapGet(GetBalance, "balance/{tenantId:int}").Produces<CreditBalanceDto>(StatusCodes.Status200OK);

        // ===== TenantAdmin or SuperAdmin =====
        var tenantOrAdmin = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // Transaction history is an admin/billing concern — the create flow never needs it.
        tenantOrAdmin
            .MapGet(GetLedger, "ledger")
            .Produces<PaginatedList<CreditTransactionDto>>(StatusCodes.Status200OK);
    }

    /// <summary>List AI Studio credit packages</summary>
    internal static async Task<IResult> GetPackages(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetCreditPackagesQuery(activeOnly));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Record a manual credit purchase for a tenant</summary>
    internal static async Task<IResult> CreatePurchase(CreateCreditPurchaseCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            lotId => Results.Created($"/api/ai-studio/credits/balance/{command.TenantId}", lotId),
            CustomResults.Problem
        );
    }

    /// <summary>Gift AI Studio credits to a tenant (no payment)</summary>
    internal static async Task<IResult> CreateGrant(GrantAiStudioCreditsCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            lotId => Results.Created($"/api/ai-studio/credits/balance/{command.TenantId}", lotId),
            CustomResults.Problem
        );
    }

    /// <summary>Get a tenant's credit balance</summary>
    internal static async Task<IResult> GetBalance(int tenantId, IMediator mediator)
    {
        var result = await mediator.Send(new GetCreditBalanceQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get a tenant's credit ledger (paged)</summary>
    internal static async Task<IResult> GetLedger([AsParameters] GetCreditLedgerQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

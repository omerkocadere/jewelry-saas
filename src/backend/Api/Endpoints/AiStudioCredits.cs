using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Application.AiStudio.Credits.CreditPackages.Get;
using KuyumSmart.Application.AiStudio.Credits.GetBalance;
using KuyumSmart.Application.AiStudio.Credits.GetLedger;
using KuyumSmart.Application.AiStudio.Credits.Purchase;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio prepaid credit wallet: package catalog (SuperAdmin CRUD), manual purchase recording,
/// and per-tenant balance + ledger views.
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

        // ===== TenantAdmin or SuperAdmin =====
        var tenantOrAdmin = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // Wallet views — tenant's own balance, or any tenant for SuperAdmin
        tenantOrAdmin
            .MapGet(GetBalance, "balance/{tenantId:int}")
            .Produces<CreditBalanceDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        tenantOrAdmin
            .MapGet(GetLedger, "ledger")
            .Produces<PaginatedList<CreditTransactionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    [EndpointSummary("List AI Studio credit packages")]
    private static async Task<IResult> GetPackages(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetCreditPackagesQuery(activeOnly));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Record a manual credit purchase for a tenant")]
    private static async Task<IResult> CreatePurchase(CreateCreditPurchaseCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            lotId => Results.Created($"/api/ai-studio/credits/balance/{command.TenantId}", lotId),
            CustomResults.Problem
        );
    }

    [EndpointSummary("Get a tenant's credit balance")]
    private static async Task<IResult> GetBalance(int tenantId, IMediator mediator)
    {
        var result = await mediator.Send(new GetCreditBalanceQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get a tenant's credit ledger (paged)")]
    private static async Task<IResult> GetLedger([AsParameters] GetCreditLedgerQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

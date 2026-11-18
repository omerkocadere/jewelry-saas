using KuyumSmart.Application.StockPurchases.CancelStockPurchase;
using KuyumSmart.Application.StockPurchases.Common;
using KuyumSmart.Application.StockPurchases.GetStockPurchaseById;
using KuyumSmart.Application.StockPurchases.GetStockPurchases;
using KuyumSmart.Application.StockPurchases.RecordStockPurchase;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Goods bought by weight from a workshop or a wholesaler (mal alış).
/// </summary>
/// <remarks>
/// <para><b>The owner's and the stock officer's, reads included.</b> A purchase says what the tenant
/// paid for its goods — the labour on every line — which is the figure withheld from the counter
/// everywhere else. So the whole group sits behind <c>CanManageStore</c>, the same roles that put
/// stock on the shelf, and a seller has no way in.</para>
///
/// <para>The policy does not decide which store's purchases an officer reaches, or which drawer one
/// may fill. That is <c>StockPurchaseAccess</c> and <c>VaultAccess</c>, in the handlers.</para>
/// </remarks>
public sealed class StockPurchases : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        group
            .MapGet(GetStockPurchases, string.Empty)
            .Produces<PaginatedList<StockPurchaseListItemDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetStockPurchaseById, "{id:int}")
            .Produces<StockPurchaseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPost(RecordStockPurchase, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // The drawer is closed, the supplier's account is, or someone moved either at once.
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(CancelStockPurchase, "{id:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Already cancelled, or the drawer no longer holds the goods the purchase put into it.
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>List stock purchases, newest first</summary>
    internal static async Task<IResult> GetStockPurchases([AsParameters] GetStockPurchasesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get one stock purchase with its lines and what it owes</summary>
    internal static async Task<IResult> GetStockPurchaseById(int id, ISender sender)
    {
        var result = await sender.Send(new GetStockPurchaseByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Record goods bought by weight: into a drawer, and onto the supplier's account</summary>
    internal static async Task<IResult> RecordStockPurchase(RecordStockPurchaseCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/StockPurchases/{id}", id), CustomResults.Problem);
    }

    /// <summary>Cancel a stock purchase, reversing the drawer and the supplier's account</summary>
    internal static async Task<IResult> CancelStockPurchase(int id, CancelStockPurchaseCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}

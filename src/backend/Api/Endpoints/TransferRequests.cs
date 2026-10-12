using System.Globalization;
using KuyumSmart.Application.Transfers.Cancel;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Application.Transfers.Create;
using KuyumSmart.Application.Transfers.Export;
using KuyumSmart.Application.Transfers.GetDetail;
using KuyumSmart.Application.Transfers.GetList;
using KuyumSmart.Application.Transfers.Review;

namespace KuyumSmart.Api.Endpoints;

public sealed class TransferRequests : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Every transfer-request endpoint shares the same baseline policy
        // (TenantAdmin, StockOfficer). Hoist it to the group once instead of
        // repeating .RequireAuthorization on each map. Fine-grained checks
        // (e.g. StockOfficer store scoping) live inside the command/query handlers.
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        // == Commands (write) ========================================================
        group
            .MapPost(CreateTransferRequest, string.Empty)
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(ApproveTransferRequest, "{id:int}/approve")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(RejectTransferRequest, "{id:int}/reject")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(CancelTransferRequest, "{id:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // == Queries (read) ==========================================================
        group
            .MapGet(GetTransferRequests, string.Empty)
            .Produces<PaginatedList<TransferRequestSummaryDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetTransferRequestDetail, "{id:int}")
            .Produces<TransferRequestDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapGet(ExportTransferRequest, "{id:int}/export")
            // TResponse=Stream makes .NET 10 emit an OpenAPI `type: string, format: binary` response schema.
            // A plain .Produces<byte[]>(...) is interpreted as a base64 JSON string, so the generated client
            // hands the caller text instead of a file. Mirror of the AiStudio DownloadAsset endpoint.
            // One content type is what keeps the generated method typed as a blob — see Products export.
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Xlsx)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Create a new transfer request</summary>
    /// <remarks>
    /// Creates a transfer request to move products from a source store to a target store. StockOfficers can only
    /// request transfers from their assigned store. A sold product cannot be put on a request: it stays in the store
    /// it was sold from.
    /// </remarks>
    internal static async Task<IResult> CreateTransferRequest(ISender sender, CreateTransferRequestCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Approve a pending transfer request</summary>
    /// <remarks>
    /// Approves a pending transfer request and moves the products to the target store. StockOfficers can only approve
    /// transfers targeting their assigned store. Refused while a product on the request is sold: nothing moves, and the
    /// answer names the sold products.
    /// </remarks>
    internal static async Task<IResult> ApproveTransferRequest(ISender sender, int id, ReviewTransferRequestBody body)
    {
        var result = await sender.Send(new ReviewTransferRequestCommand(id, ReviewDecision.Approve, body.ReviewNote));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Reject a pending transfer request</summary>
    /// <remarks>
    /// Rejects a pending transfer request without moving any products. StockOfficers can only reject transfers
    /// targeting their assigned store.
    /// </remarks>
    internal static async Task<IResult> RejectTransferRequest(ISender sender, int id, ReviewTransferRequestBody body)
    {
        var result = await sender.Send(new ReviewTransferRequestCommand(id, ReviewDecision.Reject, body.ReviewNote));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Cancel a pending transfer request</summary>
    /// <remarks>
    /// Cancels a pending transfer request. The original requester may cancel their own request; TenantAdmins may cancel
    /// any pending request.
    /// </remarks>
    internal static async Task<IResult> CancelTransferRequest(ISender sender, int id)
    {
        var result = await sender.Send(new CancelTransferRequestCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Get transfer requests (paginated)</summary>
    /// <remarks>
    /// Returns a paginated list of transfer requests for the current tenant. StockOfficers only see requests involving
    /// their assigned store.
    /// </remarks>
    internal static async Task<IResult> GetTransferRequests(
        ISender sender,
        [AsParameters] GetTransferRequestsQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get transfer request detail</summary>
    /// <remarks>
    /// Returns the full detail of a transfer request including all product items. StockOfficers can only access
    /// requests involving their assigned store.
    /// </remarks>
    internal static async Task<IResult> GetTransferRequestDetail(ISender sender, int id)
    {
        var result = await sender.Send(new GetTransferRequestDetailQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Export a transfer request's products as Excel</summary>
    /// <remarks>
    /// Returns an .xlsx workbook listing the products in the transfer request (code, name, gross/net weight).
    /// StockOfficers can only export requests involving their assigned store.
    /// </remarks>
    internal static async Task<IResult> ExportTransferRequest(ISender sender, int id)
    {
        var result = await sender.Send(new GetTransferRequestExportQuery(id));
        // Invariant: the request's own culture would print the day with slashes, in a file name.
        var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return result.Match(
            bytes => Results.File(bytes, ExportContentTypes.Xlsx, $"transfer-{id}-{today}.xlsx"),
            CustomResults.Problem
        );
    }
}

/// <summary>Request body for approve and reject operations.</summary>
public sealed record ReviewTransferRequestBody(string? ReviewNote);

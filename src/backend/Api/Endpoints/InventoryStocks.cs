using System.Net.ServerSentEvents;
using System.Text.Json;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.InventoryStocks.CancelQrScan;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Application.InventoryStocks.FinalizeQrScan;
using KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;
using KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;
using KuyumSmart.Application.InventoryStocks.GetInventoryStocks;
using KuyumSmart.Application.InventoryStocks.GetQrScanLive;
using KuyumSmart.Application.InventoryStocks.JoinQrScan;
using KuyumSmart.Application.InventoryStocks.RegisterQrScanItem;
using KuyumSmart.Application.InventoryStocks.StartQrScan;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Endpoints;

public sealed class InventoryStocks : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // == CanManageStore (TenantAdmin, StockOfficer) ================================
        var canManageStoreGroup = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        canManageStoreGroup
            .MapGet(GetInventoryStockList, string.Empty)
            .Produces<PaginatedList<InventoryStockReportDto>>(StatusCodes.Status200OK);

        canManageStoreGroup
            .MapGet(GetInventoryScanReport, "{id:int}")
            .Produces<InventoryStockReportDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        canManageStoreGroup
            .MapGet(GetInventoryScanProducts, "{inventoryStockId:int}/products")
            .Produces<PaginatedList<InventoryProductDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // == Authenticated (any role) ================================================
        // Write operations are further guarded inside command handlers
        // (TenantAdmin OR session owner). Route-level auth is the baseline check.
        var authGroup = groupBuilder.MapGroup(string.Empty).RequireAuthorization();

        authGroup
            .MapPost(StartQrScan, "qr/start")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        authGroup
            .MapPost(JoinQrScan, "qr/{id:int}/join")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        authGroup
            .MapPost(RegisterQrScanItem, "qr/{id:int}/items")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        authGroup
            .MapGet(StreamQrScanEvents, "qr/{id:int}/events")
            .Produces<QrScanLiveDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        authGroup
            .MapPost(FinalizeQrScan, "qr/{id:int}/finalize")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        authGroup
            .MapPost(CancelQrScan, "qr/{id:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    // ===== INVENTORY STOCK HANDLERS =====

    /// <summary>List inventory stock snapshots</summary>
    /// <remarks>
    /// Returns a paginated list of completed inventory stock snapshots for the current tenant. Supports filtering by
    /// date range and search term.
    /// </remarks>
    internal static async Task<IResult> GetInventoryStockList(
        ISender sender,
        [AsParameters] GetInventoryStocksQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get inventory scan report</summary>
    /// <remarks>
    /// Retrieves the summary report of a completed inventory scan, including total product count, matched and unmatched
    /// quantities.
    /// </remarks>
    internal static async Task<IResult> GetInventoryScanReport(ISender sender, int id)
    {
        var result = await sender.Send(new GetInventoryScanReportQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get scanned products for an inventory stock</summary>
    /// <remarks>
    /// Returns a paginated list of products that were scanned during a specific inventory session, including quantities
    /// and discrepancies.
    /// </remarks>
    internal static async Task<IResult> GetInventoryScanProducts(
        ISender sender,
        [AsParameters] GetInventoryScanProductsQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    // ===== QR SCAN HANDLERS =====

    /// <summary>Start a new QR scan session</summary>
    /// <remarks>
    /// Creates a new inventory QR scan session and returns its ID. The caller automatically becomes the session owner
    /// (TenantAdmin required). Other users can join via POST qr/{id}/join.
    /// </remarks>
    internal static async Task<IResult> StartQrScan(ISender sender, [FromBody] StartQrScanCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Join an existing QR scan session</summary>
    /// <remarks>
    /// Registers the calling user as a participant in the specified active QR scan session. A user can only participate
    /// in one active session at a time.
    /// </remarks>
    internal static async Task<IResult> JoinQrScan(ISender sender, int id)
    {
        var result = await sender.Send(new JoinQrScanCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Register a scanned product item</summary>
    /// <remarks>
    /// Records a single product QR scan within an active session. Returns the updated item count for that product so
    /// the mobile client can give instant feedback.
    /// </remarks>
    internal static async Task<IResult> RegisterQrScanItem(
        ISender sender,
        int id,
        [FromBody] RegisterQrScanItemCommand body
    )
    {
        var result = await sender.Send(body with { InventoryStockId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Stream QR scan events (SSE)</summary>
    /// <remarks>
    /// Opens a Server-Sent Events stream for the specified QR scan session. Delivers an 'initial-state' event with
    /// current scan data, then real-time 'scan-item' and 'status-changed' events until the session closes. A 'ping'
    /// keepalive event is sent every 30 s to prevent proxy idle-timeout disconnects.
    /// </remarks>
    internal static async Task<IResult> StreamQrScanEvents(
        int id,
        ISender sender,
        IQrScanEventBus eventBus,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        ILogger<InventoryStocks> logger,
        IHostApplicationLifetime lifetime,
        CancellationToken ct
    )
    {
        // Subscribe FIRST — avoids a race where an event fires between the state query
        // and the subscribe call (that event would be silently lost).
        var reader = eventBus.Subscribe(id);

        var liveResult = await sender.Send(new GetQrScanLiveQuery(id, 20), ct);
        if (liveResult.IsFailure)
        {
            eventBus.Unsubscribe(id, reader);
            return CustomResults.Problem(liveResult);
        }

        var initialEvent = new SseItem<string>(
            JsonSerializer.Serialize(liveResult.Value, jsonOptions.Value.SerializerOptions),
            eventType: SseEventTypes.InitialState
        );

        // Bus events are already serialized (QrScanBusEvent.Data) and carry their own event type.
        return TypedResults.ServerSentEvents(
            ServerSentEventStream.Stream(
                initialEvent,
                reader,
                evt => new SseItem<string>(evt.Data, eventType: evt.EventType),
                () => eventBus.Unsubscribe(id, reader),
                logger,
                "qr-scan",
                lifetime.ApplicationStopping,
                ct
            )
        );
    }

    /// <summary>Finalize a QR scan session</summary>
    /// <remarks>
    /// Closes the QR scan session and commits the scanned quantities as the new inventory snapshot. Only the session
    /// owner (TenantAdmin) or a SuperAdmin can finalize.
    /// </remarks>
    internal static async Task<IResult> FinalizeQrScan(ISender sender, int id)
    {
        var result = await sender.Send(new FinalizeQrScanCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Cancel a QR scan session</summary>
    /// <remarks>
    /// Discards all scanned data and marks the session as cancelled without creating an inventory snapshot. Only the
    /// session owner (TenantAdmin) or a SuperAdmin can cancel.
    /// </remarks>
    internal static async Task<IResult> CancelQrScan(ISender sender, int id)
    {
        var result = await sender.Send(new CancelQrScanCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}

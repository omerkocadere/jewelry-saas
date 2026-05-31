using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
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
        // == TenantAdmin or SuperAdmin ================================================
        var tenantAdminOrSuperGroup = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        tenantAdminOrSuperGroup
            .MapGet(GetInventoryStockList, string.Empty)
            .Produces<PaginatedList<InventoryStockReportDto>>(StatusCodes.Status200OK);

        tenantAdminOrSuperGroup
            .MapGet(GetInventoryScanReport, "{id:int}")
            .Produces<InventoryStockReportDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        tenantAdminOrSuperGroup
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

    [EndpointSummary("List inventory stock snapshots")]
    [EndpointDescription(
        "Returns a paginated list of completed inventory stock snapshots for the current tenant. "
            + "Supports filtering by date range and search term."
    )]
    private static async Task<IResult> GetInventoryStockList(
        ISender sender,
        [AsParameters] GetInventoryStocksQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get inventory scan report")]
    [EndpointDescription(
        "Retrieves the summary report of a completed inventory scan, including total product count, "
            + "matched and unmatched quantities."
    )]
    private static async Task<IResult> GetInventoryScanReport(ISender sender, int id)
    {
        var result = await sender.Send(new GetInventoryScanReportQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get scanned products for an inventory stock")]
    [EndpointDescription(
        "Returns a paginated list of products that were scanned during a specific inventory session, "
            + "including quantities and discrepancies."
    )]
    private static async Task<IResult> GetInventoryScanProducts(
        ISender sender,
        [AsParameters] GetInventoryScanProductsQuery query
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    // ===== QR SCAN HANDLERS =====

    [EndpointSummary("Start a new QR scan session")]
    [EndpointDescription(
        "Creates a new inventory QR scan session and returns its ID. "
            + "The caller automatically becomes the session owner (TenantAdmin required). "
            + "Other users can join via POST qr/{id}/join."
    )]
    private static async Task<IResult> StartQrScan(ISender sender, [FromBody] StartQrScanCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Join an existing QR scan session")]
    [EndpointDescription(
        "Registers the calling user as a participant in the specified active QR scan session. "
            + "A user can only participate in one active session at a time."
    )]
    private static async Task<IResult> JoinQrScan(ISender sender, int id)
    {
        var result = await sender.Send(new JoinQrScanCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Register a scanned product item")]
    [EndpointDescription(
        "Records a single product QR scan within an active session. "
            + "Returns the updated item count for that product so the mobile client can give instant feedback."
    )]
    private static async Task<IResult> RegisterQrScanItem(
        ISender sender,
        int id,
        [FromBody] RegisterQrScanItemCommand body
    )
    {
        var result = await sender.Send(body with { InventoryStockId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Stream QR scan events (SSE)")]
    [EndpointDescription(
        "Opens a Server-Sent Events stream for the specified QR scan session. "
            + "Delivers an 'initial-state' event with current scan data, then real-time "
            + "'scan-item' and 'status-changed' events until the session closes. "
            + "A 'ping' keepalive event is sent every 30 s to prevent proxy idle-timeout disconnects."
    )]
    private static async Task<IResult> StreamQrScanEvents(
        int id,
        ISender sender,
        IQrScanEventBus eventBus,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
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

        var initialJson = JsonSerializer.Serialize(liveResult.Value, jsonOptions.Value.SerializerOptions);
        return TypedResults.ServerSentEvents(GetEventStream(initialJson, reader, eventBus, id, ct));
    }

    [EndpointSummary("Finalize a QR scan session")]
    [EndpointDescription(
        "Closes the QR scan session and commits the scanned quantities as the new inventory snapshot. "
            + "Only the session owner (TenantAdmin) or a SuperAdmin can finalize."
    )]
    private static async Task<IResult> FinalizeQrScan(ISender sender, int id)
    {
        var result = await sender.Send(new FinalizeQrScanCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Cancel a QR scan session")]
    [EndpointDescription(
        "Discards all scanned data and marks the session as cancelled without creating an inventory snapshot. "
            + "Only the session owner (TenantAdmin) or a SuperAdmin can cancel."
    )]
    private static async Task<IResult> CancelQrScan(ISender sender, int id)
    {
        var result = await sender.Send(new CancelQrScanCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async IAsyncEnumerable<SseItem<string>> GetEventStream(
        string initialJson,
        ChannelReader<QrScanBusEvent> reader,
        IQrScanEventBus eventBus,
        int id,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        yield return new SseItem<string>(initialJson, eventType: SseEventTypes.InitialState);

        try
        {
            while (true)
            {
                // null  → 30 s idle timeout, send ping
                // false → channel completed, session ended
                // true  → items available, drain the buffer
                var canRead = await WaitToReadOrPingAsync(reader, ct);

                if (canRead is null)
                {
                    yield return new SseItem<string>(string.Empty, eventType: SseEventTypes.Ping);
                    continue;
                }

                if (!canRead.Value)
                    break;

                while (reader.TryRead(out var evt))
                    yield return new SseItem<string>(evt.Data, eventType: evt.EventType);
            }
        }
        finally
        {
            eventBus.Unsubscribe(id, reader);
        }
    }

    /// <summary>
    /// Waits for the channel to have data, with a 30-second keepalive timeout.
    /// Returns <see langword="true"/> when items are available,
    /// <see langword="false"/> when the channel is complete or the client disconnected, and
    /// <see langword="null"/> when the 30-second timeout fires (caller should send a ping).
    /// </summary>
    private static async Task<bool?> WaitToReadOrPingAsync(ChannelReader<QrScanBusEvent> reader, CancellationToken ct)
    {
        using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        pingCts.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            return await reader.WaitToReadAsync(pingCts.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false; // client disconnected — signal graceful shutdown, no error
        }
        catch (OperationCanceledException)
        {
            return null; // 30-second timer fired — send ping
        }
    }
}

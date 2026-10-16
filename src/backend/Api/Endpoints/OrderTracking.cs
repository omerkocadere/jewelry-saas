using System.Net.ServerSentEvents;
using System.Text.Json;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Catalog.ClassifyCatalogProducts;
using KuyumSmart.Application.OrderTracking.Catalog.GetOrderCatalog;
using KuyumSmart.Application.OrderTracking.Catalog.UpdateCatalogProduct;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.AddCall;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.RecordShipment;
using KuyumSmart.Application.OrderTracking.Orders.SetLineStage;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Application.OrderTracking.Places.GetPlaces;
using KuyumSmart.Application.OrderTracking.Places.ParseAddress;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductGroup;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductKind;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductGroup;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductKind;
using KuyumSmart.Application.OrderTracking.Setup.SetImportFrom;
using KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;
using KuyumSmart.Application.OrderTracking.Setup.SyncNow;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Sipariş Takip — every order of a web shop in one list: typed from WhatsApp, or read in from ikas; tracked through
/// production and shipping. Route prefix: /api/order-tracking
/// </summary>
public class OrderTracking : IEndpointGroup
{
    public static TenantModules RequiredModule => TenantModules.OrderTracking;

    public static string? RoutePrefix => "/api/order-tracking";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== Every shop role: the staff enter and move orders =====
        var staff = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        staff
            .MapGet(GetTrackedOrders, "orders")
            .Produces<PaginatedList<TrackedOrderListItemDto>>(StatusCodes.Status200OK);

        // Stream (not byte[]) → binary OpenAPI schema → the generated client returns the file's bytes. One content type:
        // two would send Orval down its Accept-header branch and type the answer as a string.
        staff
            .MapGet(ExportTrackedOrders, "orders/export")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.OctetStream);

        staff.MapGet(StreamOrderArrivals, "orders/stream").Produces<OrderArrival>(StatusCodes.Status200OK);

        staff
            .MapGet(GetTrackedOrder, "orders/{id:int}")
            .Produces<TrackedOrderDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapPost(CreateTrackedOrder, "orders")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        staff
            .MapPut(UpdateTrackedOrder, "orders/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(UpdateTrackedOrderTerms, "orders/{id:int}/terms")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(SetTrackedOrderLineStage, "orders/{id:int}/lines/{lineId:int}/stage")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapPost(AddTrackedOrderCall, "orders/{id:int}/calls")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapPut(RecordTrackedOrderShipment, "orders/{id:int}/shipment")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPost(CancelTrackedOrder, "orders/{id:int}/cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // A POST that changes nothing: the customer's message travels in the body, never in a URL that a log keeps.
        staff
            .MapPost(ParseOrderAddress, "address/parse")
            .Produces<ParsedAddress>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        staff.MapGet(GetTurkeyPlaces, "places").Produces<IReadOnlyList<TurkeyCity>>(StatusCodes.Status200OK);

        staff.MapGet(GetOrderCatalog, "catalog").Produces<PaginatedList<CatalogProductDto>>(StatusCodes.Status200OK);

        staff.MapGet(GetOrderTrackingSetup, "setup").Produces<OrderTrackingSetupDto>(StatusCodes.Status200OK);

        // ===== The owner: how the panel is set up =====
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapPut(UpdateCatalogProduct, "catalog/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapPost(ClassifyCatalogProducts, "catalog/classify")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapPost(SyncOrderTrackingNow, "sync")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPost(SaveProductKind, "kinds")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        owner
            .MapDelete(DeleteProductKind, "kinds/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPost(SaveProductGroup, "groups")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        owner
            .MapDelete(DeleteProductGroup, "groups/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPost(SaveProductionStage, "stages")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPut(SetVariantMapping, "mappings/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapPut(SetOrderImportFrom, "import-from")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();
    }

    /// <summary>List the shop's orders</summary>
    /// <remarks>Both channels, newest first unless asked otherwise. The search matches letters however they are spaced.</remarks>
    internal static async Task<IResult> GetTrackedOrders(ISender sender, [AsParameters] GetTrackedOrdersQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Export the shop's orders</summary>
    /// <remarks>The orders the list's filter shows, one row per piece, as Excel or CSV.</remarks>
    internal static async Task<IResult> ExportTrackedOrders(
        ISender sender,
        [AsParameters] ExportTrackedOrdersQuery query
    )
    {
        var result = await sender.Send(query);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return result.Match(
            bytes => ExportContentTypes.File(bytes, query.Format, $"siparisler-{today}"),
            CustomResults.Problem
        );
    }

    /// <summary>Stream the shop's new orders</summary>
    /// <remarks>
    /// Server-Sent Events: an empty 'initial-state', then an 'order-arrived' event for each order the panel takes in —
    /// typed or from the web shop — and a 'ping' every 30 s.
    /// </remarks>
    internal static IResult StreamOrderArrivals(
        ICurrentUser currentUser,
        IOrderArrivalBus arrivals,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        ILogger<OrderTracking> logger,
        CancellationToken ct
    )
    {
        if (currentUser.TenantId is not { } tenantId)
            return Results.Forbid();

        var reader = arrivals.Subscribe(tenantId);
        var serializerOptions = jsonOptions.Value.SerializerOptions;

        return TypedResults.ServerSentEvents(
            ServerSentEventStream.Stream(
                new SseItem<string>("{}", eventType: SseEventTypes.InitialState),
                reader,
                arrival => new SseItem<string>(
                    JsonSerializer.Serialize(arrival, serializerOptions),
                    eventType: SseEventTypes.OrderArrived
                ),
                () => arrivals.Unsubscribe(tenantId, reader),
                logger,
                "order-arrivals",
                ct
            )
        );
    }

    /// <summary>Get one order in full</summary>
    internal static async Task<IResult> GetTrackedOrder(ISender sender, int id)
    {
        var result = await sender.Send(new GetTrackedOrderQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Enter an order</summary>
    /// <remarks>An order taken in a WhatsApp chat, or a web order sent again. Answers the new order's id.</remarks>
    internal static async Task<IResult> CreateTrackedOrder(ISender sender, CreateTrackedOrderCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/order-tracking/orders/{id}", id), CustomResults.Problem);
    }

    /// <summary>Change an order typed in the panel</summary>
    internal static async Task<IResult> UpdateTrackedOrder(ISender sender, int id, UpdateTrackedOrderCommand command)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Change what the shop decides about an order</summary>
    /// <remarks>The kind, the ship-after date, urgency and the notes — any order, a web one included.</remarks>
    internal static async Task<IResult> UpdateTrackedOrderTerms(
        ISender sender,
        int id,
        UpdateTrackedOrderTermsCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Move a piece of an order to a production stage</summary>
    internal static async Task<IResult> SetTrackedOrderLineStage(
        ISender sender,
        int id,
        int lineId,
        SetTrackedOrderLineStageRequest request
    )
    {
        var result = await sender.Send(new SetTrackedOrderLineStageCommand(id, lineId, request.StageId));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Record a call to the customer</summary>
    internal static async Task<IResult> AddTrackedOrderCall(ISender sender, int id, AddTrackedOrderCallCommand command)
    {
        var result = await sender.Send(command with { OrderId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Record the parcel of an order typed in the panel</summary>
    internal static async Task<IResult> RecordTrackedOrderShipment(
        ISender sender,
        int id,
        RecordTrackedOrderShipmentCommand command
    )
    {
        var result = await sender.Send(command with { OrderId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Cancel an order typed in the panel</summary>
    internal static async Task<IResult> CancelTrackedOrder(ISender sender, int id)
    {
        var result = await sender.Send(new CancelTrackedOrderCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Split a pasted message into name, phone and address</summary>
    /// <remarks>Suggestions for the order form, worked out on this server from Turkey's list of provinces and districts.</remarks>
    internal static async Task<IResult> ParseOrderAddress(ISender sender, ParseOrderAddressQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List Turkey's provinces and their districts</summary>
    internal static async Task<IResult> GetTurkeyPlaces(ISender sender)
    {
        var result = await sender.Send(new GetTurkeyPlacesQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the catalogue</summary>
    /// <remarks>The web shop's products, with the shop's kind, groups and stock-or-drawing for each.</remarks>
    internal static async Task<IResult> GetOrderCatalog(ISender sender, [AsParameters] GetOrderCatalogQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get what the panel's forms choose from</summary>
    /// <remarks>Kinds with their groups, production stages, variant mappings, and where the web-shop sync stands.</remarks>
    internal static async Task<IResult> GetOrderTrackingSetup(ISender sender)
    {
        var result = await sender.Send(new GetOrderTrackingSetupQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Classify one catalogue product</summary>
    internal static async Task<IResult> UpdateCatalogProduct(
        ISender sender,
        int id,
        UpdateCatalogProductCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Classify many catalogue products at once</summary>
    internal static async Task<IResult> ClassifyCatalogProducts(ISender sender, ClassifyCatalogProductsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Read the web shop now</summary>
    /// <remarks>Queues a sync of the orders — and of the products too when asked — instead of waiting for the next turn.</remarks>
    internal static async Task<IResult> SyncOrderTrackingNow(ISender sender, SyncOrderTrackingNowCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(() => Results.Accepted(), CustomResults.Problem);
    }

    /// <summary>Add or rename a kind of piece</summary>
    internal static async Task<IResult> SaveProductKind(ISender sender, SaveProductKindCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Remove a kind of piece</summary>
    internal static async Task<IResult> DeleteProductKind(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteProductKindCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Add or rename a product group</summary>
    internal static async Task<IResult> SaveProductGroup(ISender sender, SaveProductGroupCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Remove a product group</summary>
    internal static async Task<IResult> DeleteProductGroup(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteProductGroupCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Add or change a production stage</summary>
    internal static async Task<IResult> SaveProductionStage(ISender sender, SaveProductionStageCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>File a variant type under a line column</summary>
    /// <remarks>The web orders already in the panel are read again and refiled.</remarks>
    internal static async Task<IResult> SetVariantMapping(ISender sender, int id, SetVariantMappingRequest request)
    {
        var result = await sender.Send(new SetVariantMappingCommand(id, request.Field));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Set how far back web orders are brought in</summary>
    internal static async Task<IResult> SetOrderImportFrom(ISender sender, SetOrderImportFromCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}

/// <summary>The stage to move a piece to; none clears it.</summary>
public sealed record SetTrackedOrderLineStageRequest(int? StageId);

/// <summary>The line column a variant type fills.</summary>
public sealed record SetVariantMappingRequest(LineField Field);

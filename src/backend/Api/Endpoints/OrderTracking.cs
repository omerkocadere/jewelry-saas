using System.Globalization;
using KuyumSmart.Application.OrderTracking.Catalog.ClassifyCatalogProducts;
using KuyumSmart.Application.OrderTracking.Catalog.GetOrderCatalog;
using KuyumSmart.Application.OrderTracking.Catalog.GetOrderLineChoices;
using KuyumSmart.Application.OrderTracking.Catalog.UpdateCatalogProduct;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.AddCustomer;
using KuyumSmart.Application.OrderTracking.Customers.DeleteCustomer;
using KuyumSmart.Application.OrderTracking.Customers.GetCustomer;
using KuyumSmart.Application.OrderTracking.Customers.GetCustomerHistory;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Application.OrderTracking.Customers.UpdateCustomer;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.OrderTracking.Dhl.ExportDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlCounts;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcelSuggestions;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlUploads;
using KuyumSmart.Application.OrderTracking.Dhl.DismissDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetLastDhlUpload;
using KuyumSmart.Application.OrderTracking.Dhl.ImportDhlExport;
using KuyumSmart.Application.OrderTracking.Dhl.RestoreDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.TieDhlParcel;
using KuyumSmart.Application.OrderTracking.Dhl.UntieDhlParcel;
using KuyumSmart.Application.OrderTracking.Orders.AddCall;
using KuyumSmart.Application.OrderTracking.Orders.CancelCallBack;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.DeleteCall;
using KuyumSmart.Application.OrderTracking.Orders.DeleteTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.DismissDuplicate;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.MarkUpdated;
using KuyumSmart.Application.OrderTracking.Orders.RecordShipment;
using KuyumSmart.Application.OrderTracking.Orders.ReopenTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ResendTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.SetCallBack;
using KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;
using KuyumSmart.Application.OrderTracking.Orders.SetLineStage;
using KuyumSmart.Application.OrderTracking.Orders.UpdatePayment;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Application.OrderTracking.Places.GetPlaces;
using KuyumSmart.Application.OrderTracking.Places.ParseAddress;
using KuyumSmart.Application.OrderTracking.Setup.AddProductionStage;
using KuyumSmart.Application.OrderTracking.Setup.CountProductionStagePieces;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductGroup;
using KuyumSmart.Application.OrderTracking.Setup.DeleteCancelReason;
using KuyumSmart.Application.OrderTracking.Setup.DeletePaymentNote;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStages;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductKind;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductGroup;
using KuyumSmart.Application.OrderTracking.Setup.SaveCancelReason;
using KuyumSmart.Application.OrderTracking.Setup.SavePaymentNote;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductKind;
using KuyumSmart.Application.OrderTracking.Setup.SetDhlExport;
using KuyumSmart.Application.OrderTracking.Setup.SetImportFrom;
using KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;
using KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;
using KuyumSmart.Application.OrderTracking.Setup.SyncNow;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Sipariş Takip — every order of a web shop in one list: typed from WhatsApp, or read in from ikas; tracked through
/// production and shipping. Route prefix: /api/order-tracking
/// </summary>
public class OrderTracking : IEndpointGroup
{
    public static TenantModules RequiredModule => TenantModules.OrderTracking;

    public static string? RoutePrefix => "/api/order-tracking";

    /// <summary>The largest DHL report an upload takes, in bytes.</summary>
    public const long DhlUploadMaxBytes = 10 * 1024 * 1024;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Nothing about an order is kept, the browser's cache included: an order carries the buyer's name, phone and
        // address, and the counter's phone is shared.
        groupBuilder.AddEndpointFilter<NoStoreEndpointFilter>();

        // ===== Every tenant role: the staff enter and move orders =====
        var staff = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        staff
            .MapGet(GetTrackedOrders, "orders")
            .Produces<PaginatedList<TrackedOrderListItemDto>>(StatusCodes.Status200OK);

        // Stream (not byte[]) → binary OpenAPI schema → the generated client returns the file's bytes. One content type:
        // two would send Orval down its Accept-header branch and type the answer as a string.
        staff
            .MapGet(ExportTrackedOrders, "orders/export")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.OctetStream);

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
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPost(ResendTrackedOrder, "orders/{id:int}/resend")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(UpdateTrackedOrderPayment, "orders/{id:int}/payment")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(MarkTrackedOrderUpdated, "orders/{id:int}/marked-updated")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(DismissTrackedOrderDuplicate, "orders/{id:int}/duplicate-dismissed")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapPut(SetTrackedOrderLinesStage, "lines/stage")
            .Produces<SetLinesStageResult>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Whoever sets a stage on a piece adds one by its name from the same picker. Add only: it takes a name and nothing
        // else, so it cannot rename, recolour or delete — those stay with the owner, below.
        staff
            .MapPost(AddProductionStage, "stages/add")
            .Produces<ProductionStageDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPost(AddTrackedOrderCall, "orders/{id:int}/calls")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapPut(SetTrackedOrderCallBack, "orders/{id:int}/call-back")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapDelete(CancelTrackedOrderCallBack, "orders/{id:int}/call-back")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapDelete(DeleteTrackedOrderCall, "orders/{id:int}/calls/{callId:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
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
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPost(ReopenTrackedOrder, "orders/{id:int}/reopen")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // A POST that changes nothing: the customer's message travels in the body, never in a URL that a log keeps.
        staff
            .MapPost(ParseOrderAddress, "address/parse")
            .Produces<ParsedAddress>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        staff.MapGet(GetTurkeyPlaces, "places").Produces<IReadOnlyList<TurkeyCity>>(StatusCodes.Status200OK);

        staff
            .MapGet(GetCustomerHistory, "customers/history")
            .Produces<CustomerHistoryDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        staff
            .MapGet(GetOrderCustomers, "customers")
            .Produces<PaginatedList<OrderCustomerDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        staff
            .MapGet(GetWhatsAppCustomer, "customers/{id:int}")
            .Produces<WhatsAppCustomerDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        staff
            .MapPost(AddWhatsAppCustomer, "customers")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(UpdateWhatsAppCustomer, "customers/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapDelete(DeleteWhatsAppCustomer, "customers/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff.MapGet(GetOrderCatalog, "catalog").Produces<PaginatedList<CatalogProductDto>>(StatusCodes.Status200OK);

        staff.MapGet(GetOrderLineChoices, "catalog/choices").Produces<OrderLineChoicesDto>(StatusCodes.Status200OK);

        staff.MapGet(GetOrderTrackingSetup, "setup").Produces<OrderTrackingSetupDto>(StatusCodes.Status200OK);

        // Whoever records a shipment uploads DHL's report, which records them all.
        staff
            .MapPost(ImportDhlExport, "dhl/uploads")
            .Produces<DhlUploadDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            // A month of Eli Star's parcels is a 2 MB .xls: 10 MB leaves room for a long month, and stops a stray video
            // well short of the server's 30 MB default.
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(DhlUploadMaxBytes))
            // IFormFile endpoints get antiforgery metadata by default; CSRF is SameSite=Lax + CORS here
            // (docs/auth/COOKIE-AUTH-MIGRATION.md).
            .DisableAntiforgery();

        // The Kargolar page: the same roles that upload tie what the upload could not.
        staff
            .MapGet(GetDhlParcels, "dhl/parcels")
            .Produces<PaginatedList<DhlParcelListItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapGet(ExportDhlParcels, "dhl/parcels/export")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.OctetStream)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapGet(GetDhlCounts, "dhl/counts")
            .Produces<DhlCountsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapGet(GetDhlUploads, "dhl/uploads")
            .Produces<PaginatedList<DhlUploadDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapGet(GetDhlParcelSuggestions, "dhl/parcels/{id:int}/suggestions")
            .Produces<IReadOnlyList<DhlSuggestionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapGet(GetLastDhlUpload, "dhl/uploads/last")
            .Produces<DhlUploadDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPut(TieDhlParcel, "dhl/parcels/{id:int}/orders")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapDelete(UntieDhlParcel, "dhl/parcels/{id:int}/orders")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPost(DismissDhlParcels, "dhl/parcels/dismiss")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        staff
            .MapPost(RestoreDhlParcels, "dhl/parcels/restore")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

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
            .MapPost(DeleteProductionStages, "stages/delete")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapPost(CountProductionStagePieces, "stages/pieces")
            .Produces<StagePiecesDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        owner
            .MapPost(SaveCancelReason, "choices/cancel-reasons")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapDelete(DeleteCancelReason, "choices/cancel-reasons/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapPost(SavePaymentNote, "choices/payment-notes")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapDelete(DeletePaymentNote, "choices/payment-notes/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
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

        owner.MapPut(SetDhlExport, "dhl-export").Produces(StatusCodes.Status204NoContent);

        // Deleting an order loses its history: the owner's, and only a cancelled WhatsApp one. Cancelling is everyone's.
        owner
            .MapDelete(DeleteTrackedOrder, "orders/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner.MapPut(SetOrderChoices, "choices").Produces(StatusCodes.Status204NoContent).ProducesValidationProblem();
    }

    /// <summary>List the tenant's orders</summary>
    /// <remarks>Both channels, newest first unless asked otherwise. The search matches letters however they are spaced.</remarks>
    internal static async Task<IResult> GetTrackedOrders(ISender sender, [AsParameters] GetTrackedOrdersQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Export the tenant's orders</summary>
    /// <remarks>The orders the list's filter shows, one row per piece, as Excel or CSV.</remarks>
    internal static async Task<IResult> ExportTrackedOrders(
        ISender sender,
        [AsParameters] ExportTrackedOrdersQuery query
    )
    {
        var result = await sender.Send(query);
        var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return result.Match(
            bytes => ExportContentTypes.File(bytes, query.Format, $"siparisler-{today}"),
            CustomResults.Problem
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

    /// <summary>Change an order</summary>
    /// <remarks>
    /// Any order, a web one included: the tenant sets right what the web shop sent, and a web order so changed is
    /// marked "Güncellendi". A web order's total is the figure sent; a WhatsApp order's is its pieces and shipping.
    /// </remarks>
    internal static async Task<IResult> UpdateTrackedOrder(ISender sender, int id, UpdateTrackedOrderCommand command)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Change what the tenant decides about an order</summary>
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

    /// <summary>Send a returned order again</summary>
    /// <remarks>A new WhatsApp order of the same customer and pieces — a parcel of its own. Once per returned order.</remarks>
    internal static async Task<IResult> ResendTrackedOrder(ISender sender, int id)
    {
        var result = await sender.Send(new ResendTrackedOrderCommand(id));
        return result.Match(
            newId => Results.Created($"/api/order-tracking/orders/{newId}", newId),
            CustomResults.Problem
        );
    }

    /// <summary>Change an order's payment</summary>
    /// <remarks>How the customer pays and whether the money is in. On a web order a change marks it "Güncellendi".</remarks>
    internal static async Task<IResult> UpdateTrackedOrderPayment(
        ISender sender,
        int id,
        UpdateTrackedOrderPaymentCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Mark an order "Güncellendi", or take the mark off</summary>
    /// <remarks>
    /// A marked web order is the panel's: the next sync leaves it. Unmarked, the web shop owns it again and the next sync
    /// rewrites it. The mark is the order's, never a piece's.
    /// </remarks>
    internal static async Task<IResult> MarkTrackedOrderUpdated(
        ISender sender,
        int id,
        MarkTrackedOrderUpdatedCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Dismiss an order's duplicate warning, or bring it back</summary>
    /// <remarks>
    /// "Bu mükerrer değil": a dismissed order is no longer offered as a possible duplicate, nor makes another order one.
    /// Taken back, it is offered again. Either way a step of the order's history.
    /// </remarks>
    internal static async Task<IResult> DismissTrackedOrderDuplicate(
        ISender sender,
        int id,
        DismissTrackedOrderDuplicateCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Get a customer's history by name and phone</summary>
    /// <remarks>Their purchases and their returns, either channel — asked by the entry form before saving.</remarks>
    internal static async Task<IResult> GetCustomerHistory(
        ISender sender,
        string name,
        string phone,
        int? exceptOrderId = null
    )
    {
        var result = await sender.Send(new GetCustomerHistoryQuery(name, phone, exceptOrderId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the tenant's WhatsApp customers</summary>
    /// <remarks>One row per customer — the phone and the name — with their latest order's address, newest first.</remarks>
    internal static async Task<IResult> GetOrderCustomers(ISender sender, [AsParameters] GetOrderCustomersQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get a WhatsApp customer</summary>
    internal static async Task<IResult> GetWhatsAppCustomer(ISender sender, int id)
    {
        var result = await sender.Send(new GetWhatsAppCustomerQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Add a WhatsApp customer</summary>
    /// <remarks>A customer recorded before their first order. The same phone and name already recorded is refused.</remarks>
    internal static async Task<IResult> AddWhatsAppCustomer(ISender sender, AddWhatsAppCustomerCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/order-tracking/customers/{id}", id), CustomResults.Problem);
    }

    /// <summary>Change a WhatsApp customer</summary>
    /// <remarks>
    /// The name and phone follow on every WhatsApp order of theirs; the address is the record's own. Another recorded
    /// customer's phone and name is refused unless the two are merged.
    /// </remarks>
    internal static async Task<IResult> UpdateWhatsAppCustomer(
        ISender sender,
        int id,
        UpdateWhatsAppCustomerCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete a WhatsApp customer</summary>
    /// <remarks>Only a record with no order at all — one opened by mistake.</remarks>
    internal static async Task<IResult> DeleteWhatsAppCustomer(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteWhatsAppCustomerCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete an order typed in the panel</summary>
    /// <remarks>Only a cancelled WhatsApp order with no resend or repair made from it. The owner's.</remarks>
    internal static async Task<IResult> DeleteTrackedOrder(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteTrackedOrderCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Move many pieces to a production stage at once</summary>
    /// <remarks>The pieces the list ticked, of any orders. Only an open order's move; the others are passed over and counted.</remarks>
    internal static async Task<IResult> SetTrackedOrderLinesStage(
        ISender sender,
        SetTrackedOrderLinesStageCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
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

    /// <summary>Set the call-back day of an order</summary>
    /// <remarks>
    /// The day to call the customer again, set or moved in place — an order has one. The same day again changes nothing.
    /// </remarks>
    internal static async Task<IResult> SetTrackedOrderCallBack(
        ISender sender,
        int id,
        SetTrackedOrderCallBackCommand command
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Cancel the call-back day of an order</summary>
    /// <remarks>
    /// The tenant gives up calling the customer back: the order leaves "Aranacaklar". The calls already logged stay, and an
    /// order with no call-back changes nothing.
    /// </remarks>
    internal static async Task<IResult> CancelTrackedOrderCallBack(ISender sender, int id)
    {
        var result = await sender.Send(new CancelTrackedOrderCallBackCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete a logged call of an order</summary>
    /// <remarks>
    /// A call logged by mistake is taken out, with the timeline step that repeated its note; a step saying who took it out
    /// and when stays. Only by the one who logged it or the tenant's owner. There is no edit: delete it and log it
    /// again. The order's call-back day is not touched.
    /// </remarks>
    internal static async Task<IResult> DeleteTrackedOrderCall(ISender sender, int id, int callId)
    {
        var result = await sender.Send(new DeleteTrackedOrderCallCommand(id, callId));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Record the parcel of an order</summary>
    internal static async Task<IResult> RecordTrackedOrderShipment(
        ISender sender,
        int id,
        RecordTrackedOrderShipmentCommand command
    )
    {
        var result = await sender.Send(command with { OrderId = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Cancel an order</summary>
    /// <remarks>
    /// Says why: the reason is one of the tenant's own list, and a cancelled order always holds it. The note is free
    /// text beside it. A web order is still to be cancelled in ikas by hand.
    /// </remarks>
    internal static async Task<IResult> CancelTrackedOrder(ISender sender, int id, CancelTrackedOrderRequest request)
    {
        var result = await sender.Send(new CancelTrackedOrderCommand(id, request.Reason, request.Note));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Reopen a cancelled order</summary>
    /// <remarks>Takes a cancel back, either channel. Refused when ikas has cancelled the order too.</remarks>
    internal static async Task<IResult> ReopenTrackedOrder(ISender sender, int id)
    {
        var result = await sender.Send(new ReopenTrackedOrderCommand(id));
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
    /// <remarks>The web shop's products, with the tenant's kind, groups and stock-or-drawing for each.</remarks>
    internal static async Task<IResult> GetOrderCatalog(ISender sender, [AsParameters] GetOrderCatalogQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the values the order list's chain, size and figure filters offer</summary>
    /// <remarks>The web shop's own values, every product's or the one product's the list is narrowed to.</remarks>
    internal static async Task<IResult> GetOrderLineChoices(
        ISender sender,
        [AsParameters] GetOrderLineChoicesQuery query
    )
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

    /// <summary>Delete production stages</summary>
    /// <remarks>
    /// The pieces standing on a deleted stage keep its name, shown grey. No order's history or last activity changes.
    /// </remarks>
    /// <returns>How many stages were deleted.</returns>
    internal static async Task<IResult> DeleteProductionStages(
        ISender sender,
        DeleteProductionStagesCommand command,
        CancellationToken ct
    )
    {
        var result = await sender.Send(command, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Count the pieces standing on production stages</summary>
    /// <remarks>
    /// Read for the delete's confirmation: the pieces on the stages, and those on open orders. Both count lines, not
    /// quantities.
    /// </remarks>
    internal static async Task<IResult> CountProductionStagePieces(
        ISender sender,
        CountProductionStagePiecesQuery query,
        CancellationToken ct
    )
    {
        var result = await sender.Send(query, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Add a production stage by its name</summary>
    /// <remarks>
    /// Every tenant role adds one from the stage pickers, and the new stage is answered. Renaming, recolouring and
    /// deleting stay the owner's. A taken name is refused.
    /// </remarks>
    internal static async Task<IResult> AddProductionStage(
        ISender sender,
        AddProductionStageCommand command,
        CancellationToken ct
    )
    {
        var result = await sender.Send(command, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Add or change a production stage</summary>
    internal static async Task<IResult> SaveProductionStage(ISender sender, SaveProductionStageCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Add or change a cancel reason</summary>
    /// <remarks>A rename reaches every order that holds it. The last reason in use cannot be turned off.</remarks>
    internal static async Task<IResult> SaveCancelReason(ISender sender, SaveCancelReasonCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Delete a cancel reason no order holds</summary>
    /// <remarks>One an order holds is refused: turn it off instead.</remarks>
    internal static async Task<IResult> DeleteCancelReason(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteCancelReasonCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Add or change a payment note</summary>
    /// <remarks>A rename reaches every order that holds it.</remarks>
    internal static async Task<IResult> SavePaymentNote(ISender sender, SavePaymentNoteCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Delete a payment note no order holds</summary>
    /// <remarks>One an order holds is refused: turn it off instead.</remarks>
    internal static async Task<IResult> DeletePaymentNote(ISender sender, int id)
    {
        var result = await sender.Send(new DeletePaymentNoteCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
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

    /// <summary>Turn reading DHL's shipment export on or off</summary>
    /// <remarks>The owner's. Off, an upload is refused; parcels already tied to their orders stay.</remarks>
    internal static async Task<IResult> SetDhlExport(ISender sender, SetDhlExportCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Upload DHL's shipment report</summary>
    /// <remarks>
    /// The .xls (or .xlsx) DHL's portal exports. Each parcel ties itself to its order, or waits for a person; a row
    /// shipped on or before the cutoff day is counted and not processed. Refused while the owner has the export off.
    /// </remarks>
    /// <returns>What became of the file's rows.</returns>
    internal static async Task<IResult> ImportDhlExport(IFormFile file, ISender sender, CancellationToken ct)
    {
        using var content = file.OpenReadStream();
        var result = await sender.Send(new ImportDhlExportCommand(content, file.FileName), ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the tenant's DHL parcels</summary>
    /// <remarks>
    /// The Kargolar page's list: the parcels waiting for a person unless asked otherwise, newest ship day first, each with
    /// the order that suits it best. Refused while the owner has the export off.
    /// </remarks>
    internal static async Task<IResult> GetDhlParcels(
        ISender sender,
        [AsParameters] GetDhlParcelsQuery query,
        CancellationToken ct
    )
    {
        var result = await sender.Send(query, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Export the tenant's DHL parcels</summary>
    /// <remarks>
    /// The parcels the Kargolar list's tab and filter show, newest ship day first, as Excel or CSV. Refused while the
    /// owner has the export off.
    /// </remarks>
    internal static async Task<IResult> ExportDhlParcels(
        ISender sender,
        [AsParameters] ExportDhlParcelsQuery query,
        CancellationToken ct
    )
    {
        var result = await sender.Send(query, ct);
        var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return result.Match(
            bytes => ExportContentTypes.File(bytes, query.Format, $"kargolar-{today}"),
            CustomResults.Problem
        );
    }

    /// <summary>Count the tenant's DHL parcels and uploads</summary>
    /// <remarks>
    /// How many parcels wait for a person and how many are tied, from every upload, and how many uploads were made —
    /// whatever the list's filter. Refused while the owner has the export off.
    /// </remarks>
    internal static async Task<IResult> GetDhlCounts(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetDhlCountsQuery(), ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the tenant's DHL uploads</summary>
    /// <remarks>
    /// The upload journal, newest first: when and by whom each report was uploaded, the days it covered and what became
    /// of its rows. Refused while the owner has the export off.
    /// </remarks>
    internal static async Task<IResult> GetDhlUploads(
        ISender sender,
        [AsParameters] GetDhlUploadsQuery query,
        CancellationToken ct
    )
    {
        var result = await sender.Send(query, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Rank the orders to offer for a DHL parcel</summary>
    /// <remarks>
    /// The ten best: an order, or two of one customer's whose amounts add up to DHL's, with what agrees. Only orders
    /// without a parcel, not cancelled, placed on or before the ship day and within 120 days of it.
    /// </remarks>
    internal static async Task<IResult> GetDhlParcelSuggestions(ISender sender, int id, CancellationToken ct)
    {
        var result = await sender.Send(new GetDhlParcelSuggestionsQuery(id), ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Read the last DHL upload's summary</summary>
    /// <remarks>What the latest upload held and what became of its rows; empty before the first upload.</remarks>
    /// <returns>The summary, or no content before the first upload.</returns>
    internal static async Task<IResult> GetLastDhlUpload(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetLastDhlUploadQuery(), ct);
        return result.Match(upload => upload is null ? Results.NoContent() : Results.Ok(upload), CustomResults.Problem);
    }

    /// <summary>Tie a DHL parcel to orders by hand</summary>
    /// <remarks>
    /// One to ten orders of the tenant's, none holding another parcel. A parcel already tied leaves its old orders first.
    /// With TakeDhlAmount, the one bank-transfer WhatsApp order takes DHL's door amount as its amount left to collect.
    /// </remarks>
    internal static async Task<IResult> TieDhlParcel(
        ISender sender,
        int id,
        TieDhlParcelRequest request,
        CancellationToken ct
    )
    {
        var result = await sender.Send(new TieDhlParcelCommand(id, request.OrderIds, request.TakeDhlAmount), ct);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Undo a DHL parcel's match</summary>
    /// <remarks>
    /// The parcel leaves every order holding it, each going back to where it stood before, and returns to the waiting
    /// list, where only a person ties it again.
    /// </remarks>
    internal static async Task<IResult> UntieDhlParcel(ISender sender, int id, CancellationToken ct)
    {
        var result = await sender.Send(new UntieDhlParcelCommand(id), ct);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Set DHL parcels aside</summary>
    /// <remarks>
    /// "Yok say": the waiting parcels a person picked, or everything the Bekleyen list's filter shows, leave the waiting
    /// list for a list of their own. No upload ties them again; the table keeps them so the next upload does not bring them
    /// back as waiting. A tied parcel is untied first. With ExpectedCount, a list that changed since it was shown is refused
    /// whole. Answers how many were set aside.
    /// </remarks>
    /// <returns>How many parcels were set aside.</returns>
    internal static async Task<IResult> DismissDhlParcels(
        ISender sender,
        DismissDhlParcelsCommand command,
        CancellationToken ct
    )
    {
        var result = await sender.Send(command, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Take set-aside DHL parcels back</summary>
    /// <remarks>
    /// "Geri al": the set-aside parcels a person picked, or everything the Yok sayılanlar list's filter shows, wait for an
    /// order again; the next upload tries its rules on them. With ExpectedCount, a list that changed since it was shown is
    /// refused whole. Answers how many were taken back.
    /// </remarks>
    /// <returns>How many parcels were taken back.</returns>
    internal static async Task<IResult> RestoreDhlParcels(
        ISender sender,
        RestoreDhlParcelsCommand command,
        CancellationToken ct
    )
    {
        var result = await sender.Send(command, ct);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Set the tenant's ready-made choices</summary>
    /// <remarks>The platings and the notes the order forms offer, each list whole. The forms still take any text.</remarks>
    internal static async Task<IResult> SetOrderChoices(ISender sender, SetOrderChoicesCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}

/// <summary>The orders a DHL parcel is tied to, and whether the one bank-transfer order takes DHL's amount as what is left to collect.</summary>
public sealed record TieDhlParcelRequest(IReadOnlyList<int> OrderIds, bool TakeDhlAmount);

/// <summary>The stage to move a piece to; none clears it.</summary>
public sealed record SetTrackedOrderLineStageRequest(int? StageId);

/// <summary>Why the order is cancelled: one of the tenant's ready-made reasons, and an optional note beside
/// it.</summary>
public sealed record CancelTrackedOrderRequest(string Reason, string? Note);

/// <summary>The line column a variant type fills.</summary>
public sealed record SetVariantMappingRequest(LineField Field);

using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Products.BulkDelete;
using KuyumSmart.Application.Products.BulkMoveToStore;
using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.CreateProduct;
using KuyumSmart.Application.Products.DeleteProduct;
using KuyumSmart.Application.Products.EmptyTrash;
using KuyumSmart.Application.Products.Export;
using KuyumSmart.Application.Products.GenerateProductLabelsPdf;
using KuyumSmart.Application.Products.GenerateProductLabelsZpl;
using KuyumSmart.Application.Products.GetById;
using KuyumSmart.Application.Products.GetCategories;
using KuyumSmart.Application.Products.GetDeletedProducts;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Products.MarkAsAvailable;
using KuyumSmart.Application.Products.MarkAsSold;
using KuyumSmart.Application.Products.RestoreProduct;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Application.Products.UpdateProduct;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

public class Products : EndpointGroupBase
{
    private const string ApplicationPdf = "application/pdf";
    private const string ApplicationZpl = "application/zpl";
    private const string ApplicationXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string TextCsv = "text/csv; charset=utf-8";

    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(ScanProduct, "scan/{code:maxlength(50)}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .AllowAnonymous();

        groupBuilder
            .MapGet(GetProducts, string.Empty)
            .Produces<PaginatedList<ProductSummaryDto>>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetProductById, "{id:int}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();

        groupBuilder
            .MapPost(CreateProduct, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict) // Code already exists
            .DisableAntiforgery() // [FromForm] endpoints get antiforgery metadata by default in .NET 8+.
            // We rely on SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateProduct, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict) // Code already exists
            .DisableAntiforgery() // [FromForm] endpoints get antiforgery metadata by default in .NET 8+.
            // We rely on SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapDelete(DeleteProduct, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Trash endpoints
        groupBuilder
            .MapGet(GetDeletedProducts, "trash")
            .Produces<PaginatedList<DeletedProductDto>>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapPost(RestoreProduct, "trash/{id:int}/restore")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapDelete(PermanentDeleteProduct, "trash/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapPost(BulkPermanentDeleteProducts, "trash/bulk-delete")
            .Produces<BulkDeleteResultDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapPost(EmptyTrash, "trash/empty")
            .Produces<BulkDeleteResultDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // Bulk action endpoints
        groupBuilder
            .MapPost(BulkSoftDeleteProducts, "bulk/soft-delete")
            .Produces<BulkDeleteResultDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPost(BulkMoveProductsToStore, "bulk/move-to-store")
            .Produces<BulkMoveResultDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapGet(ExportProducts, "export")
            .Produces<byte[]>(StatusCodes.Status200OK, ApplicationXlsx, TextCsv)
            .RequireAuthorization();

        // Helper endpoints for dropdown data
        groupBuilder
            .MapGet(GetCategories, "categories")
            .Produces<List<CategoryDto>>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapPost(GenerateLabels, "labels")
            .Produces<byte[]>(StatusCodes.Status200OK, ApplicationPdf)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPost(GenerateZplLabels, "labels/zpl")
            .Produces<string>(StatusCodes.Status200OK, ApplicationZpl)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // State transition endpoints
        groupBuilder
            .MapPatch(MarkAsSold, "{id:int}/sold")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPatch(MarkAsAvailable, "{id:int}/available")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
    }

    [EndpointSummary("Scan barcode — unified ShortCode + CustomBarcode lookup")]
    [EndpointDescription(
        "Discriminates ShortCode (cross-tenant, anonymous) from CustomBarcode (tenant-scoped, auth required) via round-trip validation."
    )]
    private static async Task<IResult> ScanProduct(ISender sender, string code)
    {
        var result = await sender.Send(new ScanProductQuery(code));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get product list (paginated)")]
    private static async Task<IResult> GetProducts(ISender sender, [AsParameters] GetProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get product details by ID")]
    private static async Task<IResult> GetProductById(ISender sender, int id)
    {
        var result = await sender.Send(new GetProductByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a new product")]
    private static async Task<IResult> CreateProduct(ISender sender, [FromForm] CreateProductCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/products/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Update an existing product (including images)")]
    private static async Task<IResult> UpdateProduct(ISender sender, int id, [FromForm] UpdateProductCommand command)
    {
        // Produce a new immutable command with the route Id applied (record `with` expression)
        var commandWithId = command with
        {
            Id = id,
        };

        var result = await sender.Send(commandWithId);
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    [EndpointSummary("Move product to trash (soft delete)")]
    private static async Task<IResult> DeleteProduct(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteProductCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    [EndpointSummary("Get products in trash")]
    private static async Task<IResult> GetDeletedProducts(ISender sender, [AsParameters] GetDeletedProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Restore product from trash")]
    private static async Task<IResult> RestoreProduct(ISender sender, int id)
    {
        var result = await sender.Send(new RestoreProductCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Permanently delete product from trash")]
    private static async Task<IResult> PermanentDeleteProduct(ISender sender, int id)
    {
        var result = await sender.Send(new BulkPermanentDeleteProductsCommand([id]));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Bulk permanently delete products from trash")]
    [EndpointDescription(
        "Permanently deletes multiple products from trash in a single operation. Uses POST because some proxies strip DELETE request bodies."
    )]
    private static async Task<IResult> BulkPermanentDeleteProducts(
        ISender sender,
        BulkPermanentDeleteProductsCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Empty trash — permanently delete all trashed products")]
    private static async Task<IResult> EmptyTrash(ISender sender, EmptyTrashCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Export filtered products as Excel or CSV (max 10 000 rows, includes audit columns)")]
    private static async Task<IResult> ExportProducts(ISender sender, [AsParameters] GetProductsExportQuery query)
    {
        var result = await sender.Send(query);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return result.Match(
            bytes =>
                query.Format == ExportFormat.Csv
                    ? Results.File(bytes, TextCsv, $"products-{today}.csv")
                    : Results.File(bytes, ApplicationXlsx, $"products-{today}.xlsx"),
            CustomResults.Problem
        );
    }

    [EndpointSummary("Get all categories")]
    private static async Task<IResult> GetCategories(ISender sender)
    {
        var result = await sender.Send(new GetCategoriesQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointName(nameof(GenerateLabels))]
    [EndpointSummary("Generate bulk thermal-label PDF for selected products")]
    [EndpointDescription(
        "Generates a multi-page PDF with thermal labels for the specified product IDs. Returns application/pdf."
    )]
    private static async Task<IResult> GenerateLabels(ISender sender, GenerateProductLabelsPdfCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(
            bytes => Results.File(bytes, ApplicationPdf, $"qr-labels-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf"),
            CustomResults.Problem
        );
    }

    [EndpointSummary("Generate raw ZPL payload for direct printing via Zebra Browser Print")]
    [EndpointDescription(
        "Returns a ready-to-send ZPL batch (printer config + one label block per product) using the tenant's ZPL template when configured."
    )]
    private static async Task<IResult> GenerateZplLabels(ISender sender, GenerateProductLabelsZplCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(zpl => Results.Text(zpl, "application/zpl"), CustomResults.Problem);
    }

    [EndpointSummary("Mark product as sold")]
    [EndpointDescription(
        "Transitions an Active product to Sold state and records the sale price, currency, timestamp, and seller."
    )]
    private static async Task<IResult> MarkAsSold(ISender sender, int id, MarkAsSoldCommand command)
    {
        // Body carries SalePrice + CurrencyCode; route value overrides any Id supplied in the body.
        var commandWithId = command with
        {
            Id = id,
        };
        var result = await sender.Send(commandWithId);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Mark sold product as available again")]
    [EndpointDescription(
        "Reverts a Sold product back to Active state, e.g. when a sale is cancelled or an item is returned."
    )]
    private static async Task<IResult> MarkAsAvailable(ISender sender, int id)
    {
        var result = await sender.Send(new MarkAsAvailableCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Bulk move products to trash (soft delete)")]
    [EndpointDescription(
        "Soft-deletes multiple products in a single operation, moving them to trash. Products already in trash are silently skipped."
    )]
    private static async Task<IResult> BulkSoftDeleteProducts(ISender sender, BulkDeleteProductsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Bulk move products to a different store")]
    [EndpointDescription(
        "Moves multiple products to a specified store within the same tenant. Fails if the target store or any product is not found."
    )]
    private static async Task<IResult> BulkMoveProductsToStore(ISender sender, BulkMoveProductsToStoreCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

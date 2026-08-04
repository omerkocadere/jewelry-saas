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
using KuyumSmart.Api.Filters;
using KuyumSmart.Application.Products.GetProductImage;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Products.MarkAsAvailable;
using KuyumSmart.Application.Products.MarkAsSold;
using KuyumSmart.Application.Products.RestoreProduct;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Application.Products.Search;
using KuyumSmart.Application.Products.UpdateProduct;
using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

public class Products : IEndpointGroup
{
    private const string ApplicationPdf = "application/pdf";
    private const string ApplicationZpl = "application/zpl";
    private const string ApplicationXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string TextCsv = "text/csv; charset=utf-8";

    /// <summary>What the export declares in OpenAPI — the response is one of the two above, chosen at
    /// runtime by the <c>Format</c> query param.</summary>
    private const string ApplicationOctetStream = "application/octet-stream";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ── Anonymous ────────────────────────────────────────────────────────────
        // Both endpoints below are cross-tenant: the ShortCode decodes to (tenantId, productId) and the
        // tenant query filter is bypassed, so an unguessable code is the only credential. Each carries
        // its own per-IP limiter to blunt enumeration and bulk scraping of another tenant's catalog.
        groupBuilder
            .MapGet(ScanProduct, "scan/{code:maxlength(50)}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AllowAnonymous()
            .RequireRateLimiting(SecurityExtensions.PublicScanRateLimitPolicy);

        // Product photo for the RFID handheld terminal, addressed by the unguessable ShortCode.
        // Redirects to a signed CDN URL rather than proxying bytes — see GetProductImage below.
        groupBuilder
            .MapGet(GetProductImage, "image/{shortCode:maxlength(50)}")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AllowAnonymous()
            .RequireRateLimiting(SecurityExtensions.PublicImageRateLimitPolicy)
            // Shared-secret gate: the endpoint is anonymous but not open — callers must present the
            // device key. See DeviceAuthOptions for what that does and does not protect.
            .AddEndpointFilter<DeviceKeyEndpointFilter>();

        // ── Any authenticated user ────────────────────────────────────────────────
        var authenticated = groupBuilder.MapGroup(string.Empty).RequireAuthorization();

        authenticated
            .MapGet(GetProducts, string.Empty)
            .Produces<PaginatedList<ProductSummaryDto>>(StatusCodes.Status200OK);

        authenticated.MapGet(SearchProducts, "search").Produces<List<ProductSearchDto>>(StatusCodes.Status200OK);

        authenticated
            .MapGet(GetProductById, "{id:int}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        authenticated
            .MapGet(GetDeletedProducts, "trash")
            .Produces<PaginatedList<DeletedProductDto>>(StatusCodes.Status200OK);

        authenticated
            .MapGet(ExportProducts, "export")
            // Stream (not byte[]) makes .NET emit a binary OpenAPI schema; byte[] is read as a base64
            // JSON string, which the generated client hands back as text. See TransferRequests export.
            //
            // One content type, deliberately: declaring both xlsx and csv sent Orval down its
            // Accept-header overload branch, which never consults the binary schema and typed the
            // response as `string` — the caller then had to bypass the generated client entirely.
            // The concrete type varies with the `Format` query param, so octet-stream is the honest
            // single answer for the document.
            .Produces<Stream>(StatusCodes.Status200OK, ApplicationOctetStream);

        authenticated.MapGet(GetCategories, "categories").Produces<List<CategoryDto>>(StatusCodes.Status200OK);

        // ── AnyTenantRole (TenantAdmin + TenantUser) ─────────────────────────────
        var anyTenantRole = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        anyTenantRole
            .MapPatch(MarkAsSold, "{id:int}/sold")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
        anyTenantRole
            .MapPatch(MarkAsAvailable, "{id:int}/available")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ── CanManageStore (TenantAdmin + assigned TenantUser) ────────────────────
        var canManageStore = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        // [FromForm] endpoints must call DisableAntiforgery — see COOKIE-AUTH-MIGRATION.md.
        canManageStore
            .MapPost(CreateProduct, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .DisableAntiforgery();

        canManageStore
            .MapPut(UpdateProduct, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .DisableAntiforgery();

        // Stream (not byte[]) → binary OpenAPI schema → the generated client returns the PDF bytes.
        canManageStore.MapPost(GenerateLabels, "labels").Produces<Stream>(StatusCodes.Status200OK, ApplicationPdf);

        canManageStore
            .MapPost(GenerateZplLabels, "labels/zpl")
            .Produces<string>(StatusCodes.Status200OK, ApplicationZpl)
            .ProducesProblem(StatusCodes.Status404NotFound);

        canManageStore
            .MapPost(BulkMoveProductsToStore, "bulk/move-to-store")
            .Produces<BulkMoveResultDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ── TenantAdmin or SuperAdmin (entire trash lifecycle: trash, restore, permanent delete) ──
        var tenantAdminOrSuperAdmin = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        tenantAdminOrSuperAdmin
            .MapDelete(DeleteProduct, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        tenantAdminOrSuperAdmin
            .MapPost(RestoreProduct, "trash/{id:int}/restore")
            .Produces(StatusCodes.Status204NoContent);

        tenantAdminOrSuperAdmin
            .MapPost(BulkSoftDeleteProducts, "bulk/soft-delete")
            .Produces<BulkDeleteResultDto>(StatusCodes.Status200OK);

        tenantAdminOrSuperAdmin
            .MapDelete(PermanentDeleteProduct, "trash/{id:int}")
            .Produces(StatusCodes.Status204NoContent);

        tenantAdminOrSuperAdmin
            .MapPost(BulkPermanentDeleteProducts, "trash/bulk-delete")
            .Produces<BulkDeleteResultDto>(StatusCodes.Status200OK);

        tenantAdminOrSuperAdmin
            .MapPost(EmptyTrash, "trash/empty")
            .Produces<BulkDeleteResultDto>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Scan barcode — unified ShortCode / CustomBarcode / ProductCode lookup")]
    [EndpointDescription(
        "Auto mode: Sqids round-trip decides cross-tenant (ShortCode) vs tenant-scoped (CustomBarcode|Code). "
            + "Pass codeType=ProductCode to bypass Sqids detection and match by product Code directly."
    )]
    private static async Task<IResult> ScanProduct(
        ISender sender,
        string code,
        ScanCodeType codeType = ScanCodeType.Auto
    )
    {
        var result = await sender.Send(new ScanProductQuery(code, codeType));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get a product's primary image by ShortCode — redirects to the signed CDN URL")]
    [EndpointDescription(
        "Built for the RFID handheld terminal, which maps a scanned EPC to a ShortCode using the product "
            + "list returned by RFID_GetProductSnapshot. Responds 302 to a CloudFront signed URL; the signature "
            + "is pinned to end-of-UTC-day, so the target stays stable and cacheable for the whole day. "
            + "Any standard HTTP client (OkHttp, Glide, HttpURLConnection) follows the redirect automatically. "
            + "size accepts small (160px), medium (640px, default) or large (1600px), in any casing."
    )]
    private static async Task<IResult> GetProductImage(ISender sender, string shortCode, string? size = null)
    {
        // size stays a raw string all the way into the handler. Binding it as the enum directly would
        // make the contract case-sensitive (minimal-API enum binding has no ignoreCase, and an enum
        // can't carry the static TryParse that would fix it) and would silently accept numeric values.
        var result = await sender.Send(new GetProductImageQuery(shortCode, size));
        // 302, never 301: the signed URL rotates daily and must not be cached permanently.
        return result.Match(url => Results.Redirect(url), CustomResults.Problem);
    }

    [EndpointSummary("Get product list (paginated)")]
    private static async Task<IResult> GetProducts(ISender sender, [AsParameters] GetProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Search products in the current tenant (autocomplete)")]
    [EndpointDescription(
        "Returns up to 10 products matching the optional search term, with each product's "
            + "current image count. Used by the AI Studio 'link asset to product' picker."
    )]
    private static async Task<IResult> SearchProducts(ISender sender, string? term)
    {
        var result = await sender.Send(new SearchProductsQuery(term));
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

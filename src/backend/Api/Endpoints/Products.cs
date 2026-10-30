using KuyumSmart.Api.Filters;
using KuyumSmart.Application.Common.Helpers;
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
using KuyumSmart.Application.Products.GetProductImage;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Products.MarkAsAvailable;
using KuyumSmart.Application.Products.RestoreProduct;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Application.Products.Search;
using KuyumSmart.Application.Products.UpdateProduct;
using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

public class Products : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ── Anonymous ────────────────────────────────────────────────────────────
        // Both endpoints below are cross-tenant: the ShortCode decodes to (tenantId, productId) and the piece
        // is read in that tenant's scope, so an unguessable code is the only credential. Each carries
        // its own per-IP limiter to blunt enumeration and bulk scraping of another tenant's catalog; the scan's
        // policy counts a signed-in seller reading the tenant's own pieces (the till) per user on a budget of its own, and
        // keeps the per-IP one for an anonymous caller and for any request that asks for another tenant's catalogue.
        groupBuilder
            .MapGet(ScanProduct, "scan/{code:maxlength(50)}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // The rate lock the request named is unknown or has run out.
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.PublicScan);

        // Product photo for the RFID handheld terminal, addressed by the unguessable ShortCode.
        // Redirects to a signed CDN URL rather than proxying bytes — see GetProductImage below.
        groupBuilder
            .MapGet(GetProductImage, "image/{shortCode:maxlength(50)}")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.PublicImage)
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
            .ProducesProblem(StatusCodes.Status404NotFound)
            // The rate lock the request named is unknown or has run out.
            .ProducesProblem(StatusCodes.Status409Conflict);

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
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.OctetStream);

        authenticated.MapGet(GetCategories, "categories").Produces<List<CategoryDto>>(StatusCodes.Status200OK);

        // ── AnyTenantRole (TenantAdmin + TenantUser) ─────────────────────────────
        var anyTenantRole = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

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
        canManageStore
            .MapPost(GenerateLabels, "labels")
            .Produces<Stream>(StatusCodes.Status200OK, ExportContentTypes.Pdf);

        canManageStore
            .MapPost(GenerateZplLabels, "labels/zpl")
            .Produces<string>(StatusCodes.Status200OK, ExportContentTypes.Zpl)
            .ProducesProblem(StatusCodes.Status404NotFound);

        canManageStore
            .MapPost(BulkMoveProductsToStore, "bulk/move-to-store")
            .Produces<BulkMoveResultDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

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

    /// <summary>Scan barcode — unified ShortCode / CustomBarcode / ProductCode lookup</summary>
    /// <remarks>
    /// Resolves a ShortCode, a CustomBarcode or a product Code alike. codeType sets how far the lookup reaches, not how
    /// the value is read: OwnTenant (default) stays inside the caller's own stock, and AnyTenant additionally resolves
    /// another tenant's publicly visible product by ShortCode — which is what the public product page needs and no
    /// authenticated stock screen should ask for. rateLockId prices the product on the rate copy that lock holds
    /// instead of the live one, which is how every line of one basket comes off one reading; 409 RateLock.Expired when
    /// the lock is unknown or has run out.
    /// </remarks>
    internal static async Task<IResult> ScanProduct(
        ISender sender,
        string code,
        ScanCodeType codeType = ScanCodeType.OwnTenant,
        Guid? rateLockId = null
    )
    {
        var result = await sender.Send(new ScanProductQuery(code, codeType, rateLockId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get a product's primary image by ShortCode — redirects to the signed CDN URL</summary>
    /// <remarks>
    /// Built for the RFID handheld terminal, which maps a scanned EPC to a ShortCode using the product list returned by
    /// RFID_GetProductSnapshot. Responds 302 to a CloudFront signed URL; the signature is pinned to end-of-UTC-day, so
    /// the target stays stable and cacheable for the whole day. Any standard HTTP client (OkHttp, Glide,
    /// HttpURLConnection) follows the redirect automatically. size accepts small (160px), medium (640px, default) or
    /// large (1600px), in any casing.
    /// </remarks>
    internal static async Task<IResult> GetProductImage(ISender sender, string shortCode, string? size = null)
    {
        // size stays a raw string all the way into the handler. Binding it as the enum directly would
        // make the contract case-sensitive (minimal-API enum binding has no ignoreCase, and an enum
        // can't carry the static TryParse that would fix it) and would silently accept numeric values.
        var result = await sender.Send(new GetProductImageQuery(shortCode, size));
        // 302, never 301: the signed URL rotates daily and must not be cached permanently.
        return result.Match(url => Results.Redirect(url), CustomResults.Problem);
    }

    /// <summary>Get product list (paginated)</summary>
    internal static async Task<IResult> GetProducts(ISender sender, [AsParameters] GetProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Search products in the current tenant (autocomplete)</summary>
    /// <remarks>
    /// Returns up to 10 products matching the optional search term, with each product's current image count. Used by
    /// the AI Studio 'link asset to product' picker.
    /// </remarks>
    internal static async Task<IResult> SearchProducts(ISender sender, string? term)
    {
        var result = await sender.Send(new SearchProductsQuery(term));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get product details by ID</summary>
    /// <remarks>
    /// rateLockId prices the product on the rate copy that lock holds instead of the live one — what the counter asks
    /// when a basket's rate is renewed. 409 RateLock.Expired when the lock is unknown or has run out.
    /// </remarks>
    internal static async Task<IResult> GetProductById(ISender sender, int id, Guid? rateLockId = null)
    {
        var result = await sender.Send(new GetProductByIdQuery(id, rateLockId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Create a new product</summary>
    internal static async Task<IResult> CreateProduct(ISender sender, [FromForm] CreateProductCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/products/{id}", id), CustomResults.Problem);
    }

    /// <summary>Update an existing product (including images)</summary>
    internal static async Task<IResult> UpdateProduct(ISender sender, int id, [FromForm] UpdateProductCommand command)
    {
        // Produce a new immutable command with the route Id applied (record `with` expression)
        var commandWithId = command with
        {
            Id = id,
        };

        var result = await sender.Send(commandWithId);
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Move product to trash (soft delete)</summary>
    internal static async Task<IResult> DeleteProduct(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteProductCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Get products in trash</summary>
    internal static async Task<IResult> GetDeletedProducts(ISender sender, [AsParameters] GetDeletedProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Restore product from trash</summary>
    internal static async Task<IResult> RestoreProduct(ISender sender, int id)
    {
        var result = await sender.Send(new RestoreProductCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Permanently delete product from trash</summary>
    internal static async Task<IResult> PermanentDeleteProduct(ISender sender, int id)
    {
        var result = await sender.Send(new BulkPermanentDeleteProductsCommand([id]));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Bulk permanently delete products from trash</summary>
    /// <remarks>
    /// Permanently deletes multiple products from trash in a single operation. Uses POST because some proxies strip
    /// DELETE request bodies.
    /// </remarks>
    internal static async Task<IResult> BulkPermanentDeleteProducts(
        ISender sender,
        BulkPermanentDeleteProductsCommand command
    )
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Empty trash — permanently delete all trashed products</summary>
    internal static async Task<IResult> EmptyTrash(ISender sender, EmptyTrashCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Export filtered products as Excel or CSV (max 10 000 rows, includes audit columns)</summary>
    internal static async Task<IResult> ExportProducts(ISender sender, [AsParameters] GetProductsExportQuery query)
    {
        var result = await sender.Send(query);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return result.Match(
            bytes => ExportContentTypes.File(bytes, query.Format, $"products-{today}"),
            CustomResults.Problem
        );
    }

    /// <summary>Get all categories</summary>
    internal static async Task<IResult> GetCategories(ISender sender)
    {
        var result = await sender.Send(new GetCategoriesQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Generate bulk thermal-label PDF for selected products</summary>
    /// <remarks>
    /// Generates a multi-page PDF with thermal labels for the specified product IDs. Returns application/pdf.
    /// </remarks>
    internal static async Task<IResult> GenerateLabels(ISender sender, GenerateProductLabelsPdfCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(
            bytes => Results.File(bytes, ExportContentTypes.Pdf, $"qr-labels-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf"),
            CustomResults.Problem
        );
    }

    /// <summary>Generate raw ZPL payload for direct printing via Zebra Browser Print</summary>
    /// <remarks>
    /// Returns a ready-to-send ZPL batch (printer config + one label block per product) using the tenant's ZPL template
    /// when configured.
    /// </remarks>
    internal static async Task<IResult> GenerateZplLabels(ISender sender, GenerateProductLabelsZplCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(zpl => Results.Text(zpl, "application/zpl"), CustomResults.Problem);
    }

    /// <summary>Mark sold product as available again</summary>
    /// <remarks>
    /// Reverts a Sold product back to Active state, e.g. when a sale is cancelled or an item is returned.
    /// </remarks>
    internal static async Task<IResult> MarkAsAvailable(ISender sender, int id)
    {
        var result = await sender.Send(new MarkAsAvailableCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Bulk move products to trash (soft delete)</summary>
    /// <remarks>
    /// Soft-deletes multiple products in a single operation, moving them to trash. Products already in trash are
    /// silently skipped.
    /// </remarks>
    internal static async Task<IResult> BulkSoftDeleteProducts(ISender sender, BulkDeleteProductsCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Bulk move products to a different store</summary>
    /// <remarks>
    /// Moves multiple products to a specified store within the same tenant. Fails if the target store or any product is
    /// not found, and if any of them is sold: a sold product stays in the store it was sold from.
    /// </remarks>
    internal static async Task<IResult> BulkMoveProductsToStore(ISender sender, BulkMoveProductsToStoreCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.CreateProduct;
using KuyumSmart.Application.Products.DeleteProduct;
using KuyumSmart.Application.Products.GetById;
using KuyumSmart.Application.Products.GetByShortCode;
using KuyumSmart.Application.Products.GetCategories;
using KuyumSmart.Application.Products.GetDeletedProducts;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Products.PermanentDeleteProduct;
using KuyumSmart.Application.Products.RestoreProduct;
using KuyumSmart.Application.Products.UpdateProduct;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

public class Products : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetByShortCode, "short/{shortCode}")
            .WithName("GetProductByShortCode")
            .WithSummary("Get product by short code (Public Access)")
            .WithDescription(
                "Public endpoint - For QR code access. Accessible if Product.IsPublic=true and Tenant.AllowPublicProducts=true, or if the user is the product owner."
            )
            .Produces<ProductDto>(200)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .AllowAnonymous();

        groupBuilder
            .MapGet(GetProducts, string.Empty)
            .WithSummary("Get product list (paginated)")
            .Produces<PaginatedList<ProductSummaryDto>>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetProductById, "{id:int}")
            .WithSummary("Get product details by ID")
            .Produces<ProductDto>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();

        groupBuilder
            .MapPost(CreateProduct, string.Empty)
            .WithSummary("Create a new product")
            .Produces<int>(201)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .DisableAntiforgery() // [FromForm] endpoints get antiforgery metadata by default in .NET 8+.
            // We rely on SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapPut(UpdateProduct, "{id:int}")
            .WithSummary("Update an existing product (including images)")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .DisableAntiforgery() // [FromForm] endpoints get antiforgery metadata by default in .NET 8+.
            // We rely on SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapDelete(DeleteProduct, "{id:int}")
            .WithSummary("Move product to trash (soft delete)")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Trash endpoints
        groupBuilder
            .MapGet(GetDeletedProducts, "trash")
            .WithSummary("Get products in trash")
            .Produces<PaginatedList<DeletedProductDto>>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();

        groupBuilder
            .MapPost(RestoreProduct, "trash/{id:int}/restore")
            .WithSummary("Restore product from trash")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        groupBuilder
            .MapDelete(PermanentDeleteProduct, "trash/{id:int}")
            .WithSummary("Permanently delete product (soft delete)")
            .Produces(204)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Helper endpoints for dropdown data
        groupBuilder
            .MapGet(GetCategories, "categories")
            .WithSummary("Get all categories")
            .Produces<List<CategoryDto>>(200)
            .RequireAuthorization();
    }

    private static async Task<IResult> GetByShortCode(ISender sender, string shortCode)
    {
        var result = await sender.Send(new GetProductByShortCodeQuery(shortCode));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetProducts(ISender sender, [AsParameters] GetProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetProductById(ISender sender, int id)
    {
        var result = await sender.Send(new GetProductByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> CreateProduct(ISender sender, [FromForm] CreateProductCommand command)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/products/{id}", id), CustomResults.Problem);
    }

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

    private static async Task<IResult> DeleteProduct(ISender sender, int id)
    {
        var result = await sender.Send(new DeleteProductCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    private static async Task<IResult> GetDeletedProducts(ISender sender, [AsParameters] GetDeletedProductsQuery query)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> RestoreProduct(ISender sender, int id)
    {
        var result = await sender.Send(new RestoreProductCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    private static async Task<IResult> PermanentDeleteProduct(ISender sender, int id)
    {
        var result = await sender.Send(new PermanentDeleteProductCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    private static async Task<IResult> GetCategories(ISender sender)
    {
        var result = await sender.Send(new GetCategoriesQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

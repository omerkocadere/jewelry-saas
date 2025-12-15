using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.GetById;
using KuyumSmart.Application.Products.GetByShortCode;
using KuyumSmart.Application.Products.GetProducts;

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
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .AllowAnonymous();

        groupBuilder
            .MapGet(GetProducts, string.Empty)
            .WithName("GetProducts")
            .WithSummary("Get product list (paginated)")
            .WithDescription(
                "Authenticated endpoint. Regular users can only see products belonging to their own tenant. SuperAdmin (TenantId=null) can see all tenants' products (global query filter is automatically bypassed)."
            )
            .Produces<PaginatedList<ProductDto>>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireAuthorization();

        groupBuilder
            .MapGet(GetProductById, "{id:int}")
            .WithName("GetProductById")
            .WithSummary("Get product details by ID")
            .WithDescription("Authenticated endpoint. Returns product details with all image sizes.")
            .Produces<ProductDto>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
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
}

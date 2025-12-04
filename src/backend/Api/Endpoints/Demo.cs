using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.GetDemoByShortCode;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Public demo endpoints for showcase purposes.
/// All endpoints in this group are anonymous (no authentication required).
/// Data is served from Demo Tenant (TenantId = 1) only.
/// </summary>
public class Demo : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // All demo endpoints are public - no authentication required
        groupBuilder
            .MapGet(GetProductByShortCode, "products/{shortCode}")
            .WithName("GetDemoProductByShortCode")
            .WithSummary("Get demo product by ShortCode (public, no auth required)")
            .WithDescription(
                "Returns a product from the demo tenant for showcase purposes. No authentication required."
            )
            .Produces<ProductDto>(200)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .AllowAnonymous();
    }

    /// <summary>
    /// Get a product by ShortCode from the demo tenant.
    /// Example: GET /api/Demo/products/ABC123
    /// </summary>
    private static async Task<IResult> GetProductByShortCode(ISender sender, string shortCode)
    {
        var result = await sender.Send(new GetDemoProductByShortCodeQuery(shortCode));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

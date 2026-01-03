using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Admin.ShortCodes.Decode;
using KuyumSmart.Application.Admin.ShortCodes.Encode;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// SuperAdmin-only utility endpoints for ShortCode encoding/decoding.
/// Used for debugging, testing, and manual ShortCode generation.
/// </summary>
public class ShortCodes : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(EncodeHandler, "encode")
            .WithName("EncodeShortCode")
            .WithSummary("Encode TenantId + ProductId into ShortCode (SuperAdmin only)")
            .Produces<string>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireAuthorization(policy => policy.RequireRole(Roles.SuperAdmin));

        groupBuilder
            .MapPost(DecodeHandler, "decode")
            .WithName("DecodeShortCode")
            .WithSummary("Decode ShortCode into TenantId + ProductId (SuperAdmin only)")
            .Produces<DecodedShortCodeDto>(200)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireAuthorization(policy => policy.RequireRole(Roles.SuperAdmin));
    }

    static async Task<IResult> EncodeHandler(EncodeShortCodeCommand request, IMediator mediator)
    {
        var result = await mediator.Send(request);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    static async Task<IResult> DecodeHandler(DecodeShortCodeCommand request, IMediator mediator)
    {
        var result = await mediator.Send(request);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

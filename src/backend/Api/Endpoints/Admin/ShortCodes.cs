using KuyumSmart.Application.Admin.ShortCodes.Decode;
using KuyumSmart.Application.Admin.ShortCodes.Encode;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// SuperAdmin-only utility endpoints for ShortCode encoding/decoding.
/// Used for debugging, testing, and manual ShortCode generation.
/// </summary>
public class ShortCodes : IEndpointGroup
{
    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder.MapPost(EncodeShortCode, "encode").Produces<string>(200);

        groupBuilder.MapPost(DecodeShortCode, "decode").Produces<DecodedShortCodeDto>(200);
    }

    /// <summary>Encode TenantId + ProductId into ShortCode (SuperAdmin only)</summary>
    internal static async Task<IResult> EncodeShortCode(EncodeShortCodeCommand request, IMediator mediator)
    {
        var result = await mediator.Send(request);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Decode ShortCode into TenantId + ProductId (SuperAdmin only)</summary>
    internal static async Task<IResult> DecodeShortCode(DecodeShortCodeCommand request, IMediator mediator)
    {
        var result = await mediator.Send(request);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

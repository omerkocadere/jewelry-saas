using KuyumSmart.Application.AiStudio.Stats;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// SuperAdmin AI Studio like-rate analytics: which scenes/poses/cards actually earn positive signals
/// (favorite, link-to-product, download, paid upscale, edit, reproduce) relative to how often they are
/// produced. Read-only lens over the append-only asset event log.
/// </summary>
public class AiStudioStats : IEndpointGroup
{
    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder.MapGet(GetAiStudioLikeStats).Produces<IReadOnlyList<AiStudioLikeStatRow>>(200);
    }

    /// <summary>Get AI Studio like-rate statistics per card dimension</summary>
    internal static async Task<IResult> GetAiStudioLikeStats(
        StatsDimension dimension,
        JewelryType? jewelryType,
        DateTimeOffset? from,
        DateTimeOffset? to,
        ISender sender
    )
    {
        var result = await sender.Send(new GetAiStudioLikeStatsQuery(dimension, jewelryType, from, to));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

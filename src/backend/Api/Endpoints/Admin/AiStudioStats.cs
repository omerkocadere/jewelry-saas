using KuyumSmart.Application.AiStudio.Stats;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// SuperAdmin AI Studio like-rate analytics: which scenes/poses/cards actually earn positive signals
/// (favorite, link-to-product, download, paid upscale, edit, reproduce) relative to how often they are
/// produced. Read-only lens over the append-only asset event log.
/// </summary>
public class AiStudioStats : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .WithDescription("SuperAdmin AI Studio like-rate statistics.")
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetLikeStats)
            .WithName("GetAiStudioLikeStats")
            .WithSummary("Get AI Studio like-rate statistics per card dimension")
            .Produces<IReadOnlyList<AiStudioLikeStatRow>>(200);
    }

    private static async Task<IResult> GetLikeStats(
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

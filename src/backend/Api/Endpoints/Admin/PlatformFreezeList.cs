using KuyumSmart.Application.Compliance.Platform;
using KuyumSmart.Application.Compliance.Platform.GetFreezeListOverview;
using KuyumSmart.Application.Compliance.Platform.RefreshPlatformFreezeList;
using KuyumSmart.Application.Compliance.Platform.SearchFreezeList;
using KuyumSmart.Application.Compliance.Reviews;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>The platform's copy of MASAK's freeze list — for the KuyumSmart team only.</summary>
public sealed class PlatformFreezeList : IEndpointGroup
{
    public static string? RoutePrefix => "/api/platform/freeze-list";

    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetFreezeListOverview, string.Empty)
            .Produces<FreezeListOverviewDto>(StatusCodes.Status200OK);

        // A POST on purpose: what is typed here may be somebody's T.C. number, and a GET would put it in the URL, which the
        // server's request log keeps.
        groupBuilder
            .MapPost(SearchFreezeList, "search")
            .Produces<List<FreezeListEntryDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        groupBuilder
            .MapPost(RefreshPlatformFreezeList, "refresh")
            .Produces<FreezeListOverviewDto>(StatusCodes.Status200OK);
    }

    /// <summary>Get the freeze list's platform overview</summary>
    internal static async Task<IResult> GetFreezeListOverview(ISender sender) =>
        (await sender.Send(new GetFreezeListOverviewQuery())).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Search the freeze list</summary>
    internal static async Task<IResult> SearchFreezeList(SearchFreezeListQuery query, ISender sender) =>
        (await sender.Send(query)).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Refresh the freeze list from the platform screen</summary>
    internal static async Task<IResult> RefreshPlatformFreezeList(ISender sender) =>
        (await sender.Send(new RefreshPlatformFreezeListCommand())).Match(Results.Ok, CustomResults.Problem);
}

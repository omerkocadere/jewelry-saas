using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Platform.GetFreezeListOverview;

/// <summary>The platform's copy of the freeze list: when MASAK was last asked and answered, what went wrong, the versions.</summary>
/// <remarks>Not a tenant's: the list is the platform's own data, so this is not tenant-scoped and reaches the SuperAdmin.</remarks>
public sealed record GetFreezeListOverviewQuery : IQuery<FreezeListOverviewDto>;

internal sealed class GetFreezeListOverviewQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetFreezeListOverviewQuery, FreezeListOverviewDto>
{
    public async Task<Result<FreezeListOverviewDto>> Handle(
        GetFreezeListOverviewQuery request,
        CancellationToken cancellationToken
    ) => await FreezeListOverviews.ReadAsync(context, cancellationToken);
}

internal static class FreezeListOverviews
{
    private const int VersionsShown = 20;

    public static async Task<FreezeListOverviewDto> ReadAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        var status = await context
            .FreezeListStatuses.AsNoTracking()
            .SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);
        var versions = await context
            .FreezeListVersions.AsNoTracking()
            .OrderByDescending(v => v.Id)
            .Take(VersionsShown)
            .Select(v => new FreezeListVersionDto(
                v.Id,
                v.FetchedAt,
                v.ContentHash,
                v.EntryCount,
                v.UnSecurityCouncilCount,
                v.ForeignRequestCount,
                v.DomesticCount,
                v.WeaponsOfMassDestructionCount
            ))
            .ToListAsync(cancellationToken);

        return new FreezeListOverviewDto(
            status.LastAttemptAt,
            status.LastConfirmedAt,
            status.ConsecutiveFailures,
            status.LastError,
            status.LastRescannedVersionId,
            versions
        );
    }
}

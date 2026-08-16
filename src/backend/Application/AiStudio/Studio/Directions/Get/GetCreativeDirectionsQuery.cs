using System.Globalization;
using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Directions.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Directions.Get;

/// <summary>
/// Returns the creative direction catalog ordered by sort order — the flat picker grid. Global (not
/// tenant-scoped) and cached per language — the catalog is effectively static (seeded / manually managed), a
/// near-ideal cache candidate. <paramref name="ActiveOnly"/> (the picker default) hides deactivated
/// directions (and always hides the hidden "auto" row, which is seeded inactive).
/// </summary>
public sealed record GetCreativeDirectionsQuery(bool ActiveOnly = false)
    : IQuery<IReadOnlyList<DirectionDto>>,
        ICacheableQuery
{
    // Current UI culture partitions the cache — each language gets its own entry with pre-resolved display
    // strings (see the handler's localizer calls). Read directly here rather than threading Language through
    // the query, since it is a cache-key concern only, not an input the caller decides.
    string ICacheableQuery.CacheKey => $"{nameof(GetCreativeDirectionsQuery)}:{ActiveOnly}:{CultureInfo.CurrentUICulture.Name}";

    // Each cached DTO carries a CloudFront *signed* ThumbnailUrl valid only until the next UTC midnight
    // (mirrors CloudFrontSigningService.DailyExpiry). Bind the cache lifetime to that same boundary so an
    // entry can never outlive its URL and serve an already-expired (403) link — rebuilt on the first request
    // after midnight. This is the one subtlety of caching a projection that embeds a time-limited signed URL.
    TimeSpan? ICacheableQuery.Expiration
    {
        get
        {
            var utcNow = DateTimeOffset.UtcNow;
            var nextMidnightUtc = new DateTimeOffset(
                utcNow.Year,
                utcNow.Month,
                utcNow.Day,
                0,
                0,
                0,
                TimeSpan.Zero
            ).AddDays(1);
            return nextMidnightUtc - utcNow;
        }
    }

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.AiStudioDirections];
}

internal sealed class GetCreativeDirectionsQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer
) : IQueryHandler<GetCreativeDirectionsQuery, IReadOnlyList<DirectionDto>>
{
    public async Task<Result<IReadOnlyList<DirectionDto>>> Handle(
        GetCreativeDirectionsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Project only picker-facing columns at SQL level — DirectionSentence/Avoid (the actual prompt
        // content) stay internal, the composer applies them server-side and never surfaces them to the
        // client. ThumbnailUrl is resolved in-memory via the asset service after materialization, as it
        // can't translate to SQL.
        var rows = await dbContext
            .CreativeDirections.AsNoTracking()
            .WhereIf(request.ActiveOnly, d => d.IsActive)
            .OrderBy(d => d.SortOrder)
            .ThenBy(d => d.DisplayName)
            .Select(d => new
            {
                d.Key,
                d.DisplayName,
                d.Description,
                d.SortOrder,
                d.IsActive,
                d.ThumbnailKey,
            })
            .ToListAsync(cancellationToken);

        IReadOnlyList<DirectionDto> dtos =
        [
            .. rows.Select(d => new DirectionDto(
                d.Key,
                // Resolve display strings via AppTranslations for the request culture, falling back to the
                // English DB value when the key is absent (e.g. a newly added direction not yet translated).
                localizer.DirectionDisplayName(d.Key, d.DisplayName),
                localizer.DirectionDescription(d.Key, d.Description),
                d.SortOrder,
                d.IsActive,
                string.IsNullOrEmpty(d.ThumbnailKey) ? null : assets.GetAssetUrl(d.ThumbnailKey)
            )),
        ];

        return Result.Success(dtos);
    }
}

using KuyumSmart.Application.AiStudio.Studio.Scenes.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Get;

/// <summary>
/// Returns the scene tile catalog ordered by sort order — the flat picker grid. Global (not tenant-scoped)
/// and cached per language — the catalog is effectively static (seeded / manually managed), a near-ideal
/// cache candidate. <paramref name="ActiveOnly"/> (the picker default) hides deactivated tiles.
/// <paramref name="Language"/> is the current request culture (e.g. "tr-TR"), a cache partition key so each
/// language gets its own entry with pre-resolved display strings.
/// </summary>
public sealed record GetSceneFamiliesQuery(bool ActiveOnly = false, string Language = "en")
    : IQuery<IReadOnlyList<SceneFamilyDto>>,
        ICacheableQuery
{
    string ICacheableQuery.CacheKey => $"{nameof(GetSceneFamiliesQuery)}:{ActiveOnly}:{Language}";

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

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.AiStudioScenes];
}

internal sealed class GetSceneFamiliesQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer
) : IQueryHandler<GetSceneFamiliesQuery, IReadOnlyList<SceneFamilyDto>>
{
    public async Task<Result<IReadOnlyList<SceneFamilyDto>>> Handle(
        GetSceneFamiliesQuery request,
        CancellationToken cancellationToken
    )
    {
        // Project only picker-facing columns at SQL level — the creative content (SceneSentence, pools, Avoid)
        // stays internal. RecommendedChannels/CompatibleLightModes ARE projected: the picker highlights tiles
        // for the chosen channel and only offers supported light modes. ThumbnailUrl is resolved in-memory via
        // the asset service after materialization, as it can't translate to SQL.
        var rows = await dbContext
            .SceneFamilies.AsNoTracking()
            .WhereIf(request.ActiveOnly, s => s.IsActive)
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.DisplayName)
            .Select(s => new
            {
                s.Id,
                s.Key,
                s.DisplayName,
                s.Description,
                s.Category,
                s.SortOrder,
                s.IsActive,
                s.ThumbnailKey,
                s.RecommendedChannels,
                s.CompatibleLightModes,
            })
            .ToListAsync(cancellationToken);

        IReadOnlyList<SceneFamilyDto> dtos =
        [
            .. rows.Select(s => new SceneFamilyDto
            {
                Id = s.Id,
                Key = s.Key,
                // Resolve display strings via AppTranslations for the request culture.
                // Falls back to the English DB value when the key is absent (e.g. a newly added tile
                // that hasn't been translated yet).
                DisplayName = localizer[$"AiStudio.Scene.{s.Key}.DisplayName", s.DisplayName],
                Description = localizer[$"AiStudio.Scene.{s.Key}.Description", s.Description],
                Category = s.Category,
                SortOrder = s.SortOrder,
                IsActive = s.IsActive,
                ThumbnailUrl = string.IsNullOrEmpty(s.ThumbnailKey) ? null : assets.GetAssetUrl(s.ThumbnailKey),
                RecommendedChannels = s.RecommendedChannels,
                CompatibleLightModes = s.CompatibleLightModes,
            }),
        ];

        return Result.Success(dtos);
    }
}

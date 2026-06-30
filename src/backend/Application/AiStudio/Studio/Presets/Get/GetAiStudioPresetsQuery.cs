using KuyumSmart.Application.AiStudio.Studio.Presets.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Get;

/// <summary>
/// Returns the render preset catalog ordered by group then sort order. Global (not tenant-scoped) and cached
/// per language — the catalog is effectively static (seeded / manually managed), a near-ideal cache candidate.
/// <paramref name="ActiveOnly"/> (the picker default) hides deactivated presets.
/// <paramref name="Language"/> is the current request culture (e.g. "tr-TR"), a cache partition key so each
/// language gets its own entry with pre-resolved display strings.
/// </summary>
public sealed record GetAiStudioPresetsQuery(bool ActiveOnly = false, string Language = "en")
    : IQuery<IReadOnlyList<AiStudioPresetDto>>,
        ICacheableQuery
{
    public string CacheKey => $"{nameof(GetAiStudioPresetsQuery)}:{ActiveOnly}:{Language}";

    // Each cached DTO carries a CloudFront *signed* ThumbnailUrl valid only until the next UTC midnight
    // (mirrors CloudFrontSigningService.DailyExpiry). Bind the cache lifetime to that same boundary so an
    // entry can never outlive its URL and serve an already-expired (403) link — rebuilt on the first request
    // after midnight. This is the one subtlety of caching a projection that embeds a time-limited signed URL.
    public TimeSpan? Expiration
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

    public IReadOnlyCollection<string> Tags => [CacheTags.AiStudioPresets];
}

internal sealed class GetAiStudioPresetsQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer
) : IQueryHandler<GetAiStudioPresetsQuery, IReadOnlyList<AiStudioPresetDto>>
{
    public async Task<Result<IReadOnlyList<AiStudioPresetDto>>> Handle(
        GetAiStudioPresetsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Project only picker-facing columns at SQL level — the model-side style columns (Surface, Lighting, Mood,
        // Avoid) stay internal. RecommendedChannels IS projected: the picker highlights presets
        // suited to the chosen channel. ThumbnailUrl is resolved in-memory via the asset service after
        // materialization, as it can't translate to SQL.
        var rows = await dbContext
            .AiStudioPresets.AsNoTracking()
            .WhereIf(request.ActiveOnly, p => p.IsActive)
            .OrderBy(p => p.Group)
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.DisplayName)
            .Select(p => new
            {
                p.Id,
                p.Key,
                p.DisplayName,
                p.Description,
                p.Group,
                p.SortOrder,
                p.IsActive,
                p.ThumbnailKey,
                p.RecommendedChannels,
            })
            .ToListAsync(cancellationToken);

        IReadOnlyList<AiStudioPresetDto> dtos =
        [
            .. rows.Select(p => new AiStudioPresetDto
            {
                Id = p.Id,
                Key = p.Key,
                // Resolve display strings via AppTranslations for the request culture.
                // Falls back to the English DB value when the key is absent (e.g. a newly added preset
                // that hasn't been translated yet).
                DisplayName = localizer[$"AiStudio.Preset.{p.Key}.DisplayName", p.DisplayName],
                Description = localizer[$"AiStudio.Preset.{p.Key}.Description", p.Description],
                Group = p.Group,
                SortOrder = p.SortOrder,
                IsActive = p.IsActive,
                ThumbnailUrl = string.IsNullOrEmpty(p.ThumbnailKey) ? null : assets.GetAssetUrl(p.ThumbnailKey),
                RecommendedChannels = p.RecommendedChannels,
            }),
        ];

        return Result.Success(dtos);
    }
}

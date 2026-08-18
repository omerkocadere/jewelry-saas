using System.Linq.Expressions;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>
/// The one job → <see cref="AiStudioJobDto"/> mapping, shared by the two reads that serve the same polling
/// contract: <c>jobs/{id}</c> (poll a known job) and <c>jobs/active</c> (rediscover the caller's in-flight job
/// after the client lost its state). Both must return byte-identical shapes — a resumed page cannot behave
/// differently from a freshly-submitted one — so the projection and the URL-signing pass live here rather than
/// being written twice and drifting apart.
/// </summary>
internal static class AiStudioJobProjection
{
    /// <summary>
    /// SQL-translatable projection. <see cref="AiStudioAssetDto.Url"/> is filled with the raw <c>AssetKey</c>
    /// here and replaced by a signed delivery URL in <see cref="Sign"/> — CloudFront signing is not
    /// SQL-translatable, so it cannot run inside the query.
    /// </summary>
    internal static readonly Expression<Func<AiStudioJob, AiStudioJobDto>> ToDto = job => new AiStudioJobDto
    {
        Id = job.Id,
        Status = job.Status,
        // The CODE is what the query can carry; the message it resolves to is not SQL-translatable and is filled
        // in by Present() below, in the reader's own language.
        FailureCode = job.FailureCode,
        Channel = job.Channel,
        Kind = job.Kind,
        SourceAssetId = job.SourceAssetId,
        VariationCount = job.VariationCount,
        Assets = job
            .Assets.OrderBy(asset => asset.VariationNumber)
            .Select(asset => new AiStudioAssetDto
            {
                Id = asset.Id,
                VariationNumber = asset.VariationNumber,
                Channel = asset.Channel,
                Url = asset.AssetKey,
            })
            .ToList(),
    };

    /// <summary>
    /// The in-memory pass every read makes before the DTO leaves the handler: signs each asset's stored key into
    /// a delivery URL, and resolves the failure code into a sentence in the caller's language. Neither is
    /// SQL-translatable, so neither can live in <see cref="ToDto"/>.
    /// <para>One method rather than two, because both reads need both steps and a read that forgot one would
    /// ship either unusable image URLs or an untranslated error — the second being exactly the defect this
    /// replaced.</para>
    /// </summary>
    internal static AiStudioJobDto Present(AiStudioJobDto dto, IAiStudioAssetService assets, ILocalizer localizer) =>
        dto with
        {
            Assets = [.. dto.Assets.Select(asset => asset with { Url = assets.GetAssetUrl(asset.Url) })],
            FailureMessage = Explain(dto.FailureCode, localizer),
        };

    /// <summary>
    /// Turns a stored <c>Error.Code</c> into the jeweler's own sentence. Unknown or missing codes fall back to
    /// one generic line rather than to developer text: a row written before this column existed, or by a code
    /// path whose translation someone forgot, must still read as a sentence — never as an internal identifier.
    /// </summary>
    /// <remarks>
    /// The placeholder guard is the load-bearing part. Only the <c>ILocalizer[Error]</c> overload substitutes
    /// <c>MessageArgs</c>; resolving by CODE cannot, because the arguments existed at write time in a background
    /// worker and were never stored. Most codes a failed job carries are parameterless and written for this card,
    /// but a few are shared with the API surface where they take arguments — <c>AiStudio.Asset.NotFound</c> is
    /// "{0} kimliğine sahip…". Without this check the jeweler reads a literal <c>{0}</c>, which is the same class
    /// of leak as the raw developer text this whole path replaced.
    /// </remarks>
    private static string? Explain(string? failureCode, ILocalizer localizer)
    {
        if (string.IsNullOrEmpty(failureCode))
            return null;

        var generic = localizer["AiStudio.Render.Failed", "The render could not be completed."];
        var resolved = localizer[failureCode, generic];

        return resolved.Contains('{') ? generic : resolved;
    }
}

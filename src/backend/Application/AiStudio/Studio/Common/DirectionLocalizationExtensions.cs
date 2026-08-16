using KuyumSmart.Application.Common.Interfaces.Localization;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>
/// The one place that knows how a creative direction's display strings are keyed in
/// <c>AppTranslations.*.json</c>. Four handlers resolve these — the catalog, the library, the
/// inspiration gallery and its curation view — and the key layout was spelled out in each.
/// </summary>
internal static class DirectionLocalizationExtensions
{
    /// <summary>
    /// Localized name for a direction <paramref name="key"/>. Empty in, empty out; otherwise a missing
    /// translation falls back to <paramref name="fallback"/>, or to the key itself when none is given —
    /// so a since-removed direction still labels its stored rows instead of blanking them.
    /// </summary>
    public static string DirectionDisplayName(this ILocalizer localizer, string key, string? fallback = null) =>
        string.IsNullOrEmpty(key) ? string.Empty : localizer[$"AiStudio.Direction.{key}.DisplayName", fallback ?? key];

    /// <summary>
    /// Localized description for a direction <paramref name="key"/>, falling back to the English value
    /// stored on the catalog row (a newly added direction may not be translated yet).
    /// </summary>
    public static string DirectionDescription(this ILocalizer localizer, string key, string fallback) =>
        localizer[$"AiStudio.Direction.{key}.Description", fallback];
}

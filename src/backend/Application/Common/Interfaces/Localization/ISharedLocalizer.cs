namespace KuyumSmart.Application.Common.Interfaces.Localization;

/// <summary>
/// Resolves localized strings for non-error application resources such as UI labels,
/// category names, and other static reference data.
/// </summary>
/// <remarks>
/// Intentionally separate from <see cref="IErrorLocalizer"/> to keep error messages
/// and application strings in distinct resource files — avoids mixing concerns.
/// Implemented in Infrastructure using <c>IStringLocalizer&lt;SharedResources&gt;</c>
/// backed by <c>SharedResources.{tr|en|de}.json</c>.
/// </remarks>
public interface ISharedLocalizer
{
    /// <summary>
    /// Returns the localized value for <paramref name="key"/>.
    /// Falls back to <paramref name="fallback"/> if the key is not found in the resource file.
    /// </summary>
    string this[string key, string fallback] { get; }
}

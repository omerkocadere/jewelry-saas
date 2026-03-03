namespace KuyumSmart.Application.Common.Interfaces.Localization;

/// <summary>
/// Unified localization interface for the application.
/// Resolves domain error messages, general resource strings, and validation messages
/// using the current request culture (<see cref="System.Globalization.CultureInfo.CurrentUICulture"/>),
/// which is set per-request by the <c>UseRequestLocalization</c> middleware via the <c>Accept-Language</c> header.
/// </summary>
public interface ILocalizer
{
    /// <summary>
    /// Returns the localized description for the given <paramref name="error"/>.
    /// Uses <see cref="Error.Code"/> as the resource key.
    /// Falls back to <see cref="Error.DeveloperMessage"/> if no resource is found.
    /// Applies <see cref="string.Format(string, object[])"/> with <see cref="Error.Parameters"/> when present.
    /// </summary>
    string this[Error error] { get; }

    /// <summary>
    /// Returns the localized value for <paramref name="key"/>.
    /// Falls back to <paramref name="fallback"/> if the key is not found in the resource file.
    /// </summary>
    string this[string key, string fallback] { get; }

    /// <summary>Gets a localized string by resource key. Returns the key itself if not found.</summary>
    string this[string key] { get; }

    /// <summary>Gets a localized string by resource key and formats it with positional <c>{0}, {1}, …</c> arguments.</summary>
    string Format(string key, params ReadOnlySpan<object?> args);
}

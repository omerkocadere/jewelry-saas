namespace KuyumSmart.Application.Common.Interfaces.Localization;

/// <summary>
/// Provides localized validation messages resolved from shared JSON resource files.
/// Messages are resolved using <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>,
/// which is set per-request by the <c>UseRequestLocalization</c> middleware via the <c>Accept-Language</c> header.
/// Falls back to the resource key itself when no translation is found.
/// </summary>
public interface IValidationLocalizer
{
    /// <summary>Gets a localized string by resource key. Returns the key itself if not found.</summary>
    string this[string key] { get; }

    /// <summary>Gets a localized string by resource key and formats it with positional <c>{0}, {1}, …</c> arguments.</summary>
    string Format(string key, params ReadOnlySpan<object?> args);
}

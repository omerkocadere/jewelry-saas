using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

/// <summary>
/// Unified localizer that resolves domain error messages, general resource strings, and validation messages
/// from <c>AppTranslations.{culture}.json</c> using <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>,
/// which is set by the <c>UseRequestLocalization</c> middleware from the <c>Accept-Language</c> header.
/// </summary>
public class Localizer(IStringLocalizer<AppTranslations> localizer) : ILocalizer
{
    /// <inheritdoc />
    public string this[Error error]
    {
        get
        {
            var localized = localizer[error.Code];
            // Fall back to the English developer-facing DeveloperMessage if no resource key is found.
            var template = localized.ResourceNotFound ? error.DeveloperMessage : localized.Value;
            return error.FormatMessage(template);
        }
    }

    /// <inheritdoc />
    public string this[string key, string fallback]
    {
        get
        {
            var localized = localizer[key];
            return localized.ResourceNotFound ? fallback : localized.Value;
        }
    }

    /// <inheritdoc />
    public string this[string key]
    {
        get
        {
            var result = localizer[key];
            return result.ResourceNotFound ? key : result.Value;
        }
    }

    /// <inheritdoc />
    public string Format(string key, params ReadOnlySpan<object?> args)
    {
        var result = localizer[key];
        var template = result.ResourceNotFound ? key : result.Value;
        try
        {
            return string.Format(template, args.ToArray());
        }
        catch (FormatException)
        {
            return template;
        }
    }
}

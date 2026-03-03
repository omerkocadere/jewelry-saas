using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

/// <summary>
/// Resolves localized validation messages using <see cref="IStringLocalizer{AppTranslations}"/>.
/// Reads from <c>AppTranslations.{culture}.json</c> — the same resource file used for all app translations.
/// </summary>
public sealed class ValidationLocalizer(IStringLocalizer<AppTranslations> localizer) : IValidationLocalizer
{
    public string this[string key]
    {
        get
        {
            var result = localizer[key];
            return result.ResourceNotFound ? key : result.Value;
        }
    }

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

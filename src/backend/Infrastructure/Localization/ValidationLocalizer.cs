using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

/// <summary>
/// Resolves localized validation messages using <see cref="IStringLocalizer{SharedErrors}"/>.
/// Reads from the same <c>SharedErrors.{culture}.json</c> resource files as <see cref="ErrorLocalizer"/>,
/// so all error and validation strings are maintained in one place.
/// </summary>
public sealed class ValidationLocalizer(IStringLocalizer<SharedErrors> localizer) : IValidationLocalizer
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

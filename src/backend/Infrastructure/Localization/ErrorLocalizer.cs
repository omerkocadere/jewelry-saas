using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

/// <summary>
/// Resolves a localized error description using <see cref="IStringLocalizer{SharedErrors}"/>.
/// The localizer automatically uses <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>,
/// which is set by the <c>UseRequestLocalization</c> middleware from the <c>Accept-Language</c> header.
/// Falls back to <see cref="Error.DeveloperMessage"/> (English) if no resource key is found.
/// </summary>
public class ErrorLocalizer(IStringLocalizer<SharedErrors> localizer) : IErrorLocalizer
{
    public string this[Error error]
    {
        get
        {
            var localized = localizer[error.Code];

            // If the resource is not found, fall back to the English developer-facing DeveloperMessage
            var template = localized.ResourceNotFound ? error.DeveloperMessage : localized.Value;

            return error.FormatMessage(template);
        }
    }
}

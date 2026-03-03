using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

/// <summary>
/// Resolves localized strings for non-error application resources (e.g., category names, UI labels)
/// using <see cref="IStringLocalizer{SharedResources}"/>.
/// The localizer automatically uses <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>,
/// which is set by the <c>UseRequestLocalization</c> middleware from the <c>Accept-Language</c> header.
/// Falls back to <paramref name="fallback"/> if no resource key is found.
/// </summary>
public class SharedLocalizer(IStringLocalizer<SharedResources> localizer) : ISharedLocalizer
{
    public string this[string key, string fallback]
    {
        get
        {
            var localized = localizer[key];
            return localized.ResourceNotFound ? fallback : localized.Value;
        }
    }
}

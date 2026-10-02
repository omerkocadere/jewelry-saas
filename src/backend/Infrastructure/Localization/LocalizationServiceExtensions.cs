using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

internal static class LocalizationServiceExtensions
{
    internal static IServiceCollection AddLocalizationServices(this IServiceCollection services)
    {
        // The translations, every language read once at startup (AppTranslationsLocalizer). The JSON files live in the
        // Api project, under its content root, since that is the startup project.
        services.AddSingleton<IStringLocalizer<AppTranslations>, AppTranslationsLocalizer>();

        // Unified localizer — resolves domain error messages, UI/reference strings, and validation messages
        // from AppTranslations.{culture}.json
        services.AddSingleton<ILocalizer, Localizer>();

        return services;
    }
}

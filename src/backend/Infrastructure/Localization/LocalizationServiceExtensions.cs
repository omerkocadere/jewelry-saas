using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Localization;

internal static class LocalizationServiceExtensions
{
    internal static IServiceCollection AddLocalizationServices(this IServiceCollection services)
    {
        // JSON localization — registration lives in Infrastructure (clean architecture: Infrastructure implements Application interfaces).
        // The physical JSON files must reside in the Api project because IHostEnvironment.ContentRootPath
        // points to the startup (Api) project at runtime, not to Infrastructure.
        //
        // PATH RESOLUTION: IStringLocalizer<AppTranslations> where AppTranslations is in KuyumSmart.Infrastructure.Localization
        //   Full name  : KuyumSmart.Infrastructure.Localization.AppTranslations
        //   Assembly   : KuyumSmart.Infrastructure → strip → Localization.AppTranslations
        //   Dots→slash : → Localization/AppTranslations
        //   + option   : → Resources/Localization/AppTranslations        (ResourcesPath = "Resources")
        //   + culture  : → Resources/Localization/AppTranslations.tr.json (resolved relative to Api/ContentRootPath)
        services.AddJsonLocalization(options => options.ResourcesPath = ["Resources"]);

        // Unified localizer — resolves domain error messages, UI/reference strings, and validation messages
        // from AppTranslations.{culture}.json
        services.AddSingleton<ILocalizer, Localizer>();

        return services;
    }
}

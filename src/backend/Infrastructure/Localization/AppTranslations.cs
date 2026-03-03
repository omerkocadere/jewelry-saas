namespace KuyumSmart.Infrastructure.Localization;

// Marker class — IStringLocalizer<AppTranslations> uses this type's namespace to compute the JSON path:
//   KuyumSmart.Infrastructure.Localization.AppTranslations
//   → strip assembly (KuyumSmart.Infrastructure) → Localization.AppTranslations
//   → dots to slashes → Localization/AppTranslations
//   → prepend ResourcesPath → Resources/Localization/AppTranslations
//   → append culture → Resources/Localization/AppTranslations.tr.json
//
// Physical files: Api/Resources/Localization/AppTranslations.{tr|en|de}.json
// NOTE: Files live in the Api project — My.Extensions.Localization.Json resolves
// paths relative to IHostEnvironment.ContentRootPath (= Api project dir at runtime).
// Contains ALL app translations: error messages, category names, UI labels.
#pragma warning disable S2094
public class AppTranslations;
#pragma warning restore S2094

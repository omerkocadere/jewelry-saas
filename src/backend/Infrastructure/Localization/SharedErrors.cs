namespace KuyumSmart.Infrastructure.Localization;

// Marker class — IStringLocalizer<SharedErrors> uses this type's namespace to compute the JSON path:
//   KuyumSmart.Infrastructure.Localization.SharedErrors
//   → strip assembly (KuyumSmart.Infrastructure) → Localization.SharedErrors
//   → dots to slashes → Localization/SharedErrors
//   → prepend ResourcesPath → Resources/Localization/SharedErrors
//   → append culture → Resources/Localization/SharedErrors.tr.json
//
// Physical files: Api/Resources/Localization/SharedErrors.{tr|en|de}.json
// NOTE: Files live in the Api project — My.Extensions.Localization.Json resolves
// paths relative to IHostEnvironment.ContentRootPath (= Api project dir at runtime).
#pragma warning disable S2094
public class SharedErrors;
#pragma warning restore S2094

namespace KuyumSmart.Infrastructure.Localization;

// Marker class — IStringLocalizer<SharedResources> uses this type's namespace to compute the JSON path:
//   KuyumSmart.Infrastructure.Localization.SharedResources
//   → strip assembly (KuyumSmart.Infrastructure) → Localization.SharedResources
//   → dots to slashes → Localization/SharedResources
//   → prepend ResourcesPath → Resources/Localization/SharedResources
//   → append culture → Resources/Localization/SharedResources.tr.json
//
// Physical files: Infrastructure/Resources/Localization/SharedResources.{tr|en|de}.json
// Purpose: Non-error application strings — category names, UI labels, static reference data.
//          Kept separate from SharedErrors.{lang}.json intentionally.
#pragma warning disable S2094
public class SharedResources;
#pragma warning restore S2094

namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// Catalog grouping for AI Studio presets — drives how presets are organized in the picker. Each group
/// targets a distinct jewelry-marketing use case. Groups are stable identifiers; their display names are
/// localized on the frontend (not stored on the entity).
/// </summary>
public enum PresetGroup
{
    /// <summary>Clean, conversion-focused catalog shots: seamless/neutral backgrounds, consistent framing.</summary>
    Ecommerce = 1,

    /// <summary>Scroll-stopping content for feeds, stories and ads: bold color, lifestyle, light play.</summary>
    SocialMedia = 2,

    /// <summary>Premium magazine-style scenes: marble, silk, dramatic light — aspirational brand imagery.</summary>
    LuxuryEditorial = 3,

    /// <summary>Natural and organic settings: water, florals, stone, sand — warm, tactile storytelling.</summary>
    NatureOrganic = 4,

    /// <summary>Occasion- and season-driven scenes: bridal, romance, religious holidays, festive sparkle.</summary>
    Seasonal = 5,

    /// <summary>Tight detail and texture studies: gemstone macros, hero close-ups, surface emphasis.</summary>
    Macro = 6,
}

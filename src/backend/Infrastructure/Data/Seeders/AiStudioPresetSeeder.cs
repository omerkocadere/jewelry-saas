using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the default AI Studio render preset catalog — a rich, jewelry-focused set across six use-case
/// groups (e-commerce, social, luxury editorial, nature, seasonal, macro). Idempotent: only inserts presets
/// whose <c>Key</c> is not already present, so re-running never duplicates and never overwrites SuperAdmin
/// edits. SuperAdmin can rename, retune, deactivate, or add presets afterwards.
/// </summary>
public static partial class AiStudioPresetSeeder
{
    // Appended to every preset's negative pack so the model never invents jewelry, text, or people.
    private const string CommonNegatives =
        "text, watermark, logo, extra jewelry, duplicated item, hands, fingers, distorted gemstones, "
        + "warped reflections, broken prongs, plastic look, oversaturation, low resolution, blurry edges";

    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        var defaults = BuildCatalog();

        var existingKeys = (await context.AiStudioPresets.Select(p => p.Key).ToListAsync()).ToHashSet(
            StringComparer.Ordinal
        );

        var added = 0;
        foreach (var seed in defaults)
        {
            if (existingKeys.Contains(seed.Key))
                continue;

            context.AiStudioPresets.Add(
                AiStudioPreset.Create(
                    seed.Key,
                    seed.DisplayName,
                    seed.Description,
                    seed.Group,
                    seed.SortOrder,
                    seed.Profile
                )
            );
            added++;
        }

        if (added > 0)
        {
            await context.SaveChangesAsync();
            LogPresetsSeeded(logger, added);
        }
        else
        {
            LogPresetsAlreadyExist(logger);
        }
    }

    private sealed record PresetSeed(
        string Key,
        string DisplayName,
        string Description,
        PresetGroup Group,
        int SortOrder,
        PresetRenderProfile Profile
    );

    private static PresetRenderProfile Recipe(
        string sceneIntent,
        string lighting,
        CropSafety cropSafety,
        decimal consistencyWeight,
        string negativeAdditions,
        string basePrompt
    ) =>
        new(
            sceneIntent,
            lighting,
            cropSafety,
            consistencyWeight,
            string.IsNullOrWhiteSpace(negativeAdditions) ? CommonNegatives : $"{negativeAdditions}, {CommonNegatives}",
            basePrompt
        );

    private static PresetSeed[] BuildCatalog() =>
        [
            // ─── E-commerce: clean, conversion-focused catalog shots ──────────────────────────
            new(
                "ecommerce-pure-white",
                "Pure White Studio",
                "Crisp seamless white background — the marketplace and webshop standard.",
                PresetGroup.Ecommerce,
                10,
                Recipe(
                    "centered on an infinite seamless pure white background with a faint, true contact shadow",
                    "bright even high-key softbox lighting, no harsh highlights, neutral white balance",
                    CropSafety.Balanced,
                    0.92m,
                    "colored background, props, busy scene, gradient",
                    "clean professional e-commerce product photo of a piece of jewelry"
                )
            ),
            new(
                "ecommerce-soft-grey-gradient",
                "Soft Grey Gradient",
                "Subtle studio grey gradient for a modern, premium catalog feel.",
                PresetGroup.Ecommerce,
                20,
                Recipe(
                    "on a smooth light-to-mid grey vertical gradient backdrop with a soft grounding shadow",
                    "diffused studio light from above, gentle falloff, controlled soft reflections",
                    CropSafety.Balanced,
                    0.9m,
                    "pure white blowout, colored tint, clutter",
                    "modern minimalist studio product photo of a piece of jewelry"
                )
            ),
            new(
                "ecommerce-reflective-acrylic",
                "Reflective Black Acrylic",
                "Glossy black acrylic surface with a clean mirror reflection — sleek and premium.",
                PresetGroup.Ecommerce,
                30,
                Recipe(
                    "resting on a polished glossy black acrylic surface producing a crisp symmetrical mirror reflection",
                    "soft key light with a subtle rim highlight to define edges against the dark surface",
                    CropSafety.Balanced,
                    0.9m,
                    "smudges, dust, double reflection, colored background",
                    "premium product photo of jewelry on reflective black acrylic"
                )
            ),
            new(
                "ecommerce-beige-podium",
                "Neutral Beige Podium",
                "Warm beige stone podium — understated, editorial-leaning catalog look.",
                PresetGroup.Ecommerce,
                40,
                Recipe(
                    "displayed on a small warm beige matte stone podium against a tonal beige backdrop",
                    "soft directional daylight from the left, gentle natural shadow",
                    CropSafety.Balanced,
                    0.88m,
                    "cold tones, harsh shadows, busy props",
                    "minimalist warm-neutral product photo of jewelry on a podium"
                )
            ),
            new(
                "ecommerce-floating-shadow",
                "Floating Soft Shadow",
                "Product floating on white with a soft drop shadow — airy and contemporary.",
                PresetGroup.Ecommerce,
                50,
                Recipe(
                    "floating slightly above a pure white surface casting a soft diffuse drop shadow beneath it",
                    "even high-key lighting with a single soft shadow direction",
                    CropSafety.Loose,
                    0.92m,
                    "harsh shadow, colored background, props",
                    "clean floating product photo of jewelry with soft shadow on white"
                )
            ),
            // ─── Social media: scroll-stopping content for feeds, stories, ads ────────────────
            new(
                "social-coral-pop",
                "Coral Color Pop",
                "Vibrant coral backdrop that stops the scroll — bold and youthful.",
                PresetGroup.SocialMedia,
                10,
                Recipe(
                    "against a saturated solid coral backdrop with a clean matching color shadow",
                    "punchy soft light, vivid yet balanced color, glossy product highlights",
                    CropSafety.Loose,
                    0.85m,
                    "muted colors, dull background",
                    "bold colorful social-media product photo of jewelry on a coral background"
                )
            ),
            new(
                "social-pastel-dream",
                "Pastel Dream",
                "Soft pink-and-lilac pastel gradient — dreamy, feminine, shareable.",
                PresetGroup.SocialMedia,
                20,
                Recipe(
                    "on a soft pastel pink and lilac gradient backdrop with delicate soft shadows",
                    "soft diffused light, airy bright exposure, gentle pastel tones",
                    CropSafety.Loose,
                    0.85m,
                    "dark mood, high contrast, neon",
                    "dreamy pastel social-media product photo of jewelry"
                )
            ),
            new(
                "social-bokeh-night",
                "Bokeh Night Lights",
                "Warm defocused city lights behind the piece — glamorous evening vibe.",
                PresetGroup.SocialMedia,
                30,
                Recipe(
                    "in the foreground with a dark scene of warm golden defocused bokeh city lights behind",
                    "warm rim and key light on the product, glowing background bokeh, shallow depth of field",
                    CropSafety.Balanced,
                    0.82m,
                    "flat lighting, daytime, cluttered foreground",
                    "glamorous evening product photo of jewelry with warm bokeh lights"
                )
            ),
            new(
                "social-lifestyle-flatlay",
                "Lifestyle Flatlay",
                "Top-down styled flatlay with tasteful accessories — relatable and aspirational.",
                PresetGroup.SocialMedia,
                40,
                Recipe(
                    "top-down flatlay on a linen surface styled with a few tasteful neutral accessories and dried florals, the jewelry as the clear hero",
                    "soft natural window light from one side, gentle realistic shadows",
                    CropSafety.Balanced,
                    0.8m,
                    "competing jewelry, overcrowded props, messy composition",
                    "styled top-down lifestyle flatlay photo featuring a piece of jewelry as the hero"
                )
            ),
            new(
                "social-neon-glow",
                "Neon Glow",
                "Trendy neon-lit dark scene — modern, edgy, eye-catching.",
                PresetGroup.SocialMedia,
                50,
                Recipe(
                    "on a dark reflective surface lit by trendy magenta and cyan neon glow",
                    "colored neon rim lighting with controlled reflections, moody dark base",
                    CropSafety.Balanced,
                    0.8m,
                    "daylight, pastel, washed-out colors",
                    "trendy neon-lit product photo of jewelry on a dark surface"
                )
            ),
            new(
                "social-negative-space",
                "Minimal Negative Space",
                "Generous empty space for captions and overlays — built for ads and stories.",
                PresetGroup.SocialMedia,
                60,
                Recipe(
                    "placed to one side of a clean solid soft-tone backdrop leaving generous empty negative space for text",
                    "soft even lighting, calm minimal mood",
                    CropSafety.Loose,
                    0.88m,
                    "centered composition, busy background, props",
                    "minimalist advertising product photo of jewelry with copy space"
                )
            ),
            // ─── Luxury editorial: premium magazine-style brand imagery ───────────────────────
            new(
                "luxury-marble-gold",
                "Marble & Gold",
                "White marble slab with warm gold accents — timeless luxury.",
                PresetGroup.LuxuryEditorial,
                10,
                Recipe(
                    "on a polished white Carrara marble slab with subtle warm gold accent elements nearby",
                    "soft directional light with warm golden highlights and elegant gentle shadows",
                    CropSafety.Balanced,
                    0.85m,
                    "cheap plastic surface, cold tones, clutter",
                    "luxury editorial product photo of jewelry on white marble with gold accents"
                )
            ),
            new(
                "luxury-black-velvet",
                "Black Velvet Spotlight",
                "Deep black velvet under a single dramatic spotlight — pure focus on the piece.",
                PresetGroup.LuxuryEditorial,
                20,
                Recipe(
                    "resting on deep black velvet that absorbs light, isolated in darkness",
                    "single dramatic spotlight from above, deep falloff into black, brilliant sparkle on gemstones",
                    CropSafety.Tight,
                    0.88m,
                    "bright background, flat even light, visible backdrop seams",
                    "dramatic luxury product photo of jewelry on black velvet under a spotlight"
                )
            ),
            new(
                "luxury-silk-drape",
                "Champagne Silk Drape",
                "Flowing champagne silk folds — soft, opulent, tactile.",
                PresetGroup.LuxuryEditorial,
                30,
                Recipe(
                    "nestled in softly flowing champagne-colored silk fabric folds",
                    "soft warm light grazing the silk to reveal its sheen, gentle highlights on the product",
                    CropSafety.Balanced,
                    0.85m,
                    "wrinkled cheap fabric, harsh light, cold tones",
                    "opulent editorial product photo of jewelry on champagne silk"
                )
            ),
            new(
                "luxury-chiaroscuro",
                "Chiaroscuro Drama",
                "Renaissance-style light and shadow — moody, artistic, gallery-worthy.",
                PresetGroup.LuxuryEditorial,
                40,
                Recipe(
                    "on a dark stone surface in a moody chiaroscuro setting with rich shadow",
                    "single soft window-like light source from the side, deep dramatic shadows, painterly contrast",
                    CropSafety.Balanced,
                    0.85m,
                    "flat lighting, bright high-key, modern props",
                    "fine-art chiaroscuro product photo of jewelry with dramatic light and shadow"
                )
            ),
            new(
                "luxury-crystal-pedestal",
                "Crystal Pedestal",
                "Glass-and-crystal pedestal with refined refractions — refined and modern.",
                PresetGroup.LuxuryEditorial,
                50,
                Recipe(
                    "elevated on a clear crystal glass pedestal with subtle light refractions, against a soft tonal backdrop",
                    "clean studio light with delicate refracted highlights through the glass",
                    CropSafety.Balanced,
                    0.87m,
                    "smudged glass, distracting background, heavy shadows",
                    "refined luxury product photo of jewelry on a crystal pedestal"
                )
            ),
            // ─── Nature & organic: warm, tactile storytelling ─────────────────────────────────
            new(
                "nature-water-ripple",
                "Water Ripple Reflection",
                "Resting on still water with gentle ripples — serene and reflective.",
                PresetGroup.NatureOrganic,
                10,
                Recipe(
                    "on the surface of perfectly still dark water with a few delicate ripples and a soft reflection",
                    "soft natural light with gentle specular sparkle on the water",
                    CropSafety.Balanced,
                    0.85m,
                    "splashing, murky water, harsh reflections",
                    "serene natural product photo of jewelry on still water with ripples"
                )
            ),
            new(
                "nature-floral-bed",
                "Fresh Floral Bed",
                "Nestled among fresh petals and blooms — fragrant, romantic, organic.",
                PresetGroup.NatureOrganic,
                20,
                Recipe(
                    "nestled gently among fresh soft-toned flower petals and small blooms, the jewelry clearly the hero",
                    "soft natural daylight, fresh and airy, gentle natural shadows",
                    CropSafety.Balanced,
                    0.82m,
                    "wilted flowers, overcrowding, competing jewelry",
                    "fresh natural product photo of jewelry resting on a bed of flower petals"
                )
            ),
            new(
                "nature-slate-stone",
                "Natural Slate Stone",
                "Dark textured slate — earthy, masculine, grounded.",
                PresetGroup.NatureOrganic,
                30,
                Recipe(
                    "placed on a dark textured natural slate stone surface with subtle mineral detail",
                    "soft directional daylight raking across the stone texture, natural soft shadow",
                    CropSafety.Balanced,
                    0.88m,
                    "smooth plastic surface, bright artificial color",
                    "earthy natural product photo of jewelry on textured slate stone"
                )
            ),
            new(
                "nature-sand-shell",
                "Sand & Seashell",
                "Fine beach sand with a seashell or two — breezy summer coastal mood.",
                PresetGroup.NatureOrganic,
                40,
                Recipe(
                    "on fine pale beach sand beside a delicate seashell, soft natural texture",
                    "warm soft sunlight, gentle coastal highlights, soft shadow in the sand",
                    CropSafety.Balanced,
                    0.84m,
                    "wet messy sand, crowded shells, harsh midday glare",
                    "breezy coastal product photo of jewelry on beach sand with a seashell"
                )
            ),
            new(
                "nature-mossy-forest",
                "Mossy Forest Light",
                "Green moss under dappled sunlight — fresh, woodland, organic.",
                PresetGroup.NatureOrganic,
                50,
                Recipe(
                    "resting on soft green forest moss with tiny natural details, woodland setting softly blurred behind",
                    "dappled warm sunlight filtering through leaves, gentle natural highlights",
                    CropSafety.Balanced,
                    0.84m,
                    "dead foliage, harsh shadows, artificial color",
                    "fresh woodland product photo of jewelry on green moss in dappled light"
                )
            ),
            // ─── Seasonal & occasion ──────────────────────────────────────────────────────────
            new(
                "seasonal-bridal-romance",
                "Bridal Romance",
                "Soft white florals and lace — the wedding-season hero look.",
                PresetGroup.Seasonal,
                10,
                Recipe(
                    "on delicate white lace beside soft white roses and baby's breath, romantic bridal styling",
                    "soft bright airy light, dreamy gentle highlights, light pastel mood",
                    CropSafety.Balanced,
                    0.85m,
                    "dark mood, bold colors, cluttered props",
                    "romantic bridal product photo of jewelry on lace with white florals"
                )
            ),
            new(
                "seasonal-valentine-red",
                "Valentine Romance",
                "Red roses and warm bokeh hearts — love-season warmth.",
                PresetGroup.Seasonal,
                20,
                Recipe(
                    "among deep red rose petals with softly defocused warm heart-shaped bokeh behind",
                    "warm romantic light, soft red glow, gentle highlights on the product",
                    CropSafety.Balanced,
                    0.83m,
                    "cold tones, harsh light, clutter",
                    "romantic Valentine product photo of jewelry with red roses and warm bokeh"
                )
            ),
            new(
                "seasonal-ramadan-crescent",
                "Ramadan Crescent",
                "Crescent moon, lanterns and deep blue-gold tones — Ramadan and Eid elegance.",
                PresetGroup.Seasonal,
                30,
                Recipe(
                    "on a deep midnight-blue velvet surface with a softly glowing crescent moon and ornate golden lanterns blurred behind",
                    "warm golden lantern glow with cool blue ambient, elegant festive sparkle",
                    CropSafety.Balanced,
                    0.85m,
                    "daytime, pastel, casual props",
                    "elegant Ramadan and Eid product photo of jewelry with crescent moon and golden lanterns"
                )
            ),
            new(
                "seasonal-new-year-sparkle",
                "New Year Sparkle",
                "Gold confetti and champagne sparkle — celebratory year-end glamour.",
                PresetGroup.Seasonal,
                40,
                Recipe(
                    "on a dark surface with falling gold confetti and softly defocused sparkling fireworks bokeh, a hint of champagne glass",
                    "warm festive light with glittering gold sparkle and shallow depth of field",
                    CropSafety.Balanced,
                    0.82m,
                    "daylight, muted colors, empty dull background",
                    "celebratory New Year product photo of jewelry with gold confetti and sparkle"
                )
            ),
            new(
                "seasonal-autumn-warmth",
                "Autumn Warmth",
                "Golden autumn leaves at golden hour — cozy seasonal warmth.",
                PresetGroup.Seasonal,
                50,
                Recipe(
                    "resting among warm golden and amber autumn leaves on a rustic wood surface",
                    "warm golden-hour light, long soft shadows, cozy amber tones",
                    CropSafety.Balanced,
                    0.84m,
                    "cold blue tones, green leaves, harsh light",
                    "cozy autumn product photo of jewelry among golden fall leaves at golden hour"
                )
            ),
            new(
                "seasonal-festive-evergreen",
                "Festive Evergreen",
                "Pine sprigs and warm holiday lights — winter holiday charm.",
                PresetGroup.Seasonal,
                60,
                Recipe(
                    "beside fresh evergreen pine sprigs with softly glowing warm holiday string lights blurred behind",
                    "warm cozy light with golden glowing bokeh, festive winter mood",
                    CropSafety.Balanced,
                    0.83m,
                    "summer scene, harsh cold light, clutter",
                    "warm festive holiday product photo of jewelry with pine and glowing lights"
                )
            ),
            // ─── Macro: tight detail and texture studies ──────────────────────────────────────
            new(
                "macro-gemstone",
                "Gemstone Macro",
                "Extreme close-up celebrating the stone's facets and fire.",
                PresetGroup.Macro,
                10,
                Recipe(
                    "extreme macro close-up centered on the gemstone, revealing facets, clarity and internal fire, background softly blurred",
                    "precise key light creating brilliant sparkle and crisp facet definition, controlled reflections",
                    CropSafety.Tight,
                    0.95m,
                    "soft focus on the stone, dust, scratches, full scene",
                    "extreme macro product photo focusing on a jewelry gemstone's facets and brilliance"
                )
            ),
            new(
                "macro-hero-closeup",
                "Hero Close-Up",
                "Tight crop with shallow depth of field — intimate and premium.",
                PresetGroup.Macro,
                20,
                Recipe(
                    "tight hero close-up of the piece with a softly blurred neutral background and shallow depth of field",
                    "soft directional key light with a gentle highlight, refined contrast",
                    CropSafety.Tight,
                    0.92m,
                    "wide scene, busy background, flat lighting",
                    "intimate hero close-up product photo of a piece of jewelry"
                )
            ),
            new(
                "macro-texture-engraving",
                "Texture & Engraving",
                "Raking light to reveal surface texture, engraving and metalwork detail.",
                PresetGroup.Macro,
                30,
                Recipe(
                    "close-up emphasizing the metal surface texture, engraving and fine craftsmanship detail",
                    "low-angle raking light to accentuate texture and engraving relief, subtle metallic highlights",
                    CropSafety.Tight,
                    0.93m,
                    "flat frontal light hiding texture, full scene, blur",
                    "detailed macro product photo highlighting jewelry texture and engraving"
                )
            ),
            new(
                "macro-light-refraction",
                "Light Refraction",
                "Prismatic light cast through the gemstone — artistic sparkle study.",
                PresetGroup.Macro,
                40,
                Recipe(
                    "close-up with a beam of light refracting through the gemstone casting subtle prismatic color onto a clean surface",
                    "focused directional light producing prismatic refraction and rainbow glints, dark controlled surround",
                    CropSafety.Tight,
                    0.9m,
                    "flat lighting, no sparkle, cluttered scene",
                    "artistic macro product photo of light refracting through a jewelry gemstone"
                )
            ),
        ];

    [LoggerMessage(LogLevel.Information, "Seeded {Count} AI Studio render preset(s)")]
    private static partial void LogPresetsSeeded(ILogger logger, int count);

    [LoggerMessage(LogLevel.Information, "AI Studio render presets already seeded; skipping")]
    private static partial void LogPresetsAlreadyExist(ILogger logger);
}

using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the curated AI Studio render preset catalog — 12 hand-tuned, jewelry-grade presets. A preset gives only
/// the main aesthetic direction (<see cref="PresetStyle"/>); the scene composer produces the actual per-variation
/// variety (surface tone, light, palette, shot role) and the universal fidelity guardrails (no people, identity
/// preserved). Macro is a variation role, not a preset; seasonal looks live under the single
/// "Campaign / Special Day" preset via SeasonalTheme. Idempotent: inserts only presets whose <c>Key</c> is missing,
/// so re-running never duplicates and never overwrites SuperAdmin edits.
/// </summary>
public static partial class AiStudioPresetSeeder
{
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
                    seed.Style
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
        PresetStyle Style
    );

    private static PresetStyle MakeStyle(
        string surface,
        string lighting,
        string mood,
        string avoid,
        params AiStudioChannel[] recommendedChannels
    ) => new(surface, lighting, mood, avoid, recommendedChannels);

    private static PresetSeed[] BuildCatalog() =>
        [
            // ─── Catalog / e-commerce: clean, faithful, conversion-focused ────────────────────
            new(
                "studio-white",
                "Pure White Studio",
                "Crisp seamless white — the marketplace and webshop standard.",
                PresetGroup.Ecommerce,
                10,
                MakeStyle(
                    "an infinite seamless pure white background with a soft, true-to-life contact shadow directly beneath the piece",
                    "bright even high-key softbox lighting wrapping the piece, neutral accurate white balance, gentle controlled specular, no blown highlights",
                    "clean faithful e-commerce catalog",
                    "colored background, gradient, props, harsh cast shadow, color cast",
                    AiStudioChannel.Ecommerce,
                    AiStudioChannel.Website
                )
            ),
            new(
                "studio-grey",
                "Soft Grey Studio",
                "Smooth premium grey gradient — modern, understated catalog feel.",
                PresetGroup.Ecommerce,
                20,
                MakeStyle(
                    "a smooth premium light-to-mid grey seamless gradient backdrop with a subtle grounding shadow",
                    "soft diffused studio light from above with gentle falloff, controlled soft reflections, accurate metal tone",
                    "modern minimalist premium catalog",
                    "pure white blowout, color tint, clutter, busy texture",
                    AiStudioChannel.Ecommerce,
                    AiStudioChannel.Website
                )
            ),
            new(
                "studio-black-contrast",
                "Black Contrast",
                "Matte dark ground, product punches forward — bold yet faithful.",
                PresetGroup.Ecommerce,
                30,
                MakeStyle(
                    "a deep matte charcoal-black surface and backdrop, the piece clearly separated from the dark ground",
                    "soft key light with a defined rim/edge light so the product never sinks into the dark background, controlled specular, deliberately low reflection",
                    "bold dramatic yet faithful catalog",
                    "glossy mirror reflection, product lost in shadow, muddy dark blur, blown highlights",
                    AiStudioChannel.Ecommerce,
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.StoryReels
                )
            ),
            // ─── Luxury editorial: premium brand imagery ──────────────────────────────────────
            new(
                "luxe-black-mirror",
                "Luxury Black Mirror",
                "Polished black surface with a clean, controlled reflection — sleek and premium.",
                PresetGroup.LuxuryEditorial,
                10,
                MakeStyle(
                    "a polished glossy black acrylic surface producing a crisp, controlled single mirror reflection",
                    "single soft directional spotlight with a clean rim highlight, controlled specular, deep elegant falloff into shadow",
                    "sleek premium editorial",
                    "double or warped reflection that confuses the product shape, smudges, dust, blown highlights, product lost in black",
                    AiStudioChannel.Magazine,
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.StoryReels,
                    AiStudioChannel.Website
                )
            ),
            new(
                "luxe-velvet",
                "Velvet",
                "Rich velvet, metal-matched — deep tones for diamonds, warm tones for gold.",
                PresetGroup.LuxuryEditorial,
                20,
                MakeStyle(
                    "rich smooth velvet — deep black or navy velvet for diamonds and white metals, warm champagne or burgundy velvet for yellow gold",
                    "soft directional light grazing the velvet, gentle highlights, brilliant controlled sparkle on any gemstones",
                    "opulent tactile editorial",
                    "furry, fuzzy, wrinkled or overpowering fabric, lint, harsh light, product overwhelmed by fabric",
                    AiStudioChannel.Magazine,
                    AiStudioChannel.InstagramFeed
                )
            ),
            new(
                "luxe-silk",
                "Champagne Silk",
                "Flowing champagne/ivory silk — soft, opulent, bridal-friendly.",
                PresetGroup.LuxuryEditorial,
                30,
                MakeStyle(
                    "softly flowing champagne, ivory or black silk and satin folds, the sheen catching gentle light, the jewelry the clear hero",
                    "soft warm light grazing the silk to reveal its sheen, delicate highlights on the product",
                    "soft opulent bridal-friendly editorial",
                    "fabric covering the product, heavy wrinkles, cheap shiny polyester look, harsh light",
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.StoryReels,
                    AiStudioChannel.Square
                )
            ),
            new(
                "luxe-golden-warm",
                "Golden Hour",
                "Warm, premium studio glow — controlled, never an outdoor sunset.",
                PresetGroup.LuxuryEditorial,
                40,
                MakeStyle(
                    "a soft warm-toned surface with a gentle premium gradient backdrop and an elegant warm ambient mood",
                    "controlled warm studio lighting with a soft golden glow — strictly an indoor studio look, not an outdoor sunset, not a window or beach scene; preserve the true metal tone and do not push the color toward orange",
                    "warm premium editorial",
                    "outdoor scene, sunset sky, window, beach, orange or sepia color cast on the metal, harsh lens flare",
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.StoryReels,
                    AiStudioChannel.Square
                )
            ),
            // ─── Natural luxury: tactile, organic surfaces ────────────────────────────────────
            new(
                "natural-marble",
                "Marble",
                "Low-vein marble — cool and refined, ideal for diamonds and white metals.",
                PresetGroup.NatureOrganic,
                10,
                MakeStyle(
                    "a polished white or soft-grey marble slab with subtle low-density natural veining, the product clearly dominant",
                    "soft diffused daylight from one side, gentle natural shadow, clean cool-neutral balance suited to diamonds and white metals",
                    "elegant refined natural luxury",
                    "heavy busy veining that competes with the product, cheap plastic look, warm color cast",
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.Website,
                    AiStudioChannel.Magazine
                )
            ),
            new(
                "natural-wood",
                "Natural Wood",
                "Warm wood grain — handcrafted mood, best for yellow gold.",
                PresetGroup.NatureOrganic,
                20,
                MakeStyle(
                    "a warm natural wood surface with soft organic grain and an understated handcrafted mood, well suited to yellow gold and artisan pieces",
                    "soft warm daylight, gentle natural shadow, accurate warm metal tone",
                    "warm artisan natural",
                    "rustic clutter, knotty distracting grain, cold color cast, busy props",
                    AiStudioChannel.Square,
                    AiStudioChannel.InstagramFeed
                )
            ),
            new(
                "natural-floral",
                "Floral Romance",
                "A few fresh petals — soft, romantic, wedding-friendly.",
                PresetGroup.NatureOrganic,
                30,
                MakeStyle(
                    "a few fresh soft-toned flower petals and small blooms, no more than three, the jewelry clearly the hero and never covered",
                    "soft natural daylight, fresh and airy, gentle natural shadows",
                    "fresh romantic wedding-friendly",
                    "wilted flowers, overcrowded or competing props, flowers covering the product",
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.Square
                )
            ),
            // ─── Campaign / occasion: one preset, sub-theme handled by the composer ────────────
            new(
                "campaign-occasion",
                "Campaign / Special Day",
                "Premium gift styling. Pick an occasion (Eid, bridal, New Year, Valentine's, Mother's Day, autumn); defaults to a neutral gift look.",
                PresetGroup.Seasonal,
                10,
                MakeStyle(
                    "a tasteful premium gift setting with subtle understated styling and gentle negative space, the piece presented as a special gift, with no specific holiday or religious motifs unless directed",
                    "soft premium light, gentle highlights, a refined celebratory mood",
                    "premium special-day gift",
                    "cluttered seasonal props, garish decorations, mixed conflicting themes",
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.StoryReels,
                    AiStudioChannel.Square
                )
            ),
            // ─── Social: modern colour ────────────────────────────────────────────────────────
            new(
                "social-pastel",
                "Pastel & Colour",
                "Clean pastel seamless backdrop — modern, youthful, scroll-stopping.",
                PresetGroup.SocialMedia,
                10,
                MakeStyle(
                    "a clean solid pastel seamless backdrop in soft pink, lilac, mint or light blue with a matching soft shadow, modern and youthful",
                    "soft even light, bright airy exposure, vivid yet balanced color, glossy controlled product highlights",
                    "modern youthful scroll-stopping",
                    "dark moody tones, neon, harsh shadows, busy background",
                    AiStudioChannel.InstagramFeed,
                    AiStudioChannel.Square,
                    AiStudioChannel.StoryReels
                )
            ),
        ];

    [LoggerMessage(LogLevel.Information, "Seeded {Count} AI Studio render preset(s)")]
    private static partial void LogPresetsSeeded(ILogger logger, int count);

    [LoggerMessage(LogLevel.Information, "AI Studio render presets already seeded; skipping")]
    private static partial void LogPresetsAlreadyExist(ILogger logger);
}

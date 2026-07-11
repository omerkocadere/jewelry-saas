using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the 26 curated AI Studio scene tiles (playbook §5.5). Each tile carries a scene sentence plus small
/// pools (props, palettes — and scene-owned placements only for Levitation/Still Water); light mood is a
/// separate axis (<see cref="LightMode"/>). Idempotent by <c>Key</c>. While <see cref="SyncExistingContent"/>
/// is true, existing tiles are content-synced from code; once false, the seeder is insert-only.
/// </summary>
public static partial class SceneFamilySeeder
{
    // One-shot pre-launch sync: existing tiles are updated from code by key. Flip to false once catalog v2
    // ships — then the seeder is insert-only and SuperAdmin edits are never overwritten.
    // readonly, not const: a const true would make the insert-only branch unreachable (CS0162).
    private static readonly bool SyncExistingContent = true;

    /// <summary>The default catalog as ready entities — used by the seeder and by tools/PromptDump (no DB needed).</summary>
    public static IReadOnlyList<SceneFamily> BuildDefaultCatalog() =>
        [
            .. BuildCatalog()
                .Select(s =>
                    SceneFamily.Create(s.Key, s.DisplayName, s.Description, s.Category, s.SortOrder, s.Content)
                ),
        ];

    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        var defaults = BuildCatalog();

        var existing = await context.SceneFamilies.ToDictionaryAsync(s => s.Key, StringComparer.Ordinal);

        var added = 0;
        var updated = 0;
        foreach (var seed in defaults)
        {
            if (existing.TryGetValue(seed.Key, out var scene))
            {
                if (!SyncExistingContent)
                    continue;

                scene.Update(seed.DisplayName, seed.Description, seed.Category, seed.SortOrder, seed.Content);
                updated++;
                continue;
            }

            context.SceneFamilies.Add(
                SceneFamily.Create(
                    seed.Key,
                    seed.DisplayName,
                    seed.Description,
                    seed.Category,
                    seed.SortOrder,
                    seed.Content
                )
            );
            added++;
        }

        if (added > 0 || updated > 0)
        {
            await context.SaveChangesAsync();
            LogScenesSeeded(logger, added, updated);
        }
        else
        {
            LogScenesAlreadyExist(logger);
        }
    }

    private sealed record SceneSeed(
        string Key,
        SceneCategory Category,
        string DisplayName,
        string Description,
        int SortOrder,
        SceneContent Content
    );

    /// <summary>Shorthand so the catalog below reads as data. <paramref name="placements"/> is the rare
    /// scene-owned placement pool (Levitation, Still Water); null means jewelry-type placements apply.</summary>
    private static SceneContent MakeContent(
        string sceneSentence,
        string[] props,
        string[] palettes,
        string avoid,
        AiStudioChannel[] channels,
        LightMode[] lightModes,
        string[]? placements = null
    ) => new(sceneSentence, props, palettes, avoid, channels, lightModes, placements);

    // Channel shorthands — the picker highlight sets used across the catalog.
    private static readonly AiStudioChannel[] Selling = [AiStudioChannel.Ecommerce, AiStudioChannel.Website];
    private static readonly AiStudioChannel[] Social =
    [
        AiStudioChannel.InstagramFeed,
        AiStudioChannel.Square,
        AiStudioChannel.StoryReels,
    ];
    private static readonly AiStudioChannel[] Editorial =
    [
        AiStudioChannel.Magazine,
        AiStudioChannel.InstagramFeed,
        AiStudioChannel.Website,
    ];

    // Light-mode shorthands. Order matters: the FIRST mode is the tile's natural default in the picker.
    private static readonly LightMode[] StudioLights = [LightMode.SoftStudio, LightMode.HardShadow];
    private static readonly LightMode[] WarmLights = [LightMode.SoftStudio, LightMode.GoldenHour];
    private static readonly LightMode[] AllLights = [LightMode.SoftStudio, LightMode.HardShadow, LightMode.GoldenHour];

    private static SceneSeed[] BuildCatalog() =>
        [
            // ─── Studio & colour (evidence: playbook §5.5) ───────────────────────────────────────────
            new(
                "studio-white",
                SceneCategory.Studio,
                "Pure White Studio",
                "Crisp seamless white — the marketplace and webshop standard.",
                10,
                MakeContent(
                    // Adjective-free shadow wording: the light clause alone defines soft vs hard.
                    "an infinite seamless pure white studio sweep with a true-to-life contact shadow directly beneath the piece",
                    [
                        "styled perfectly minimal and prop-free, the piece alone with a true-to-life contact shadow",
                        "styled prop-free on a low white block riser, a subtle step of depth",
                        "styled prop-free with the seamless sweep curving softly upward behind the piece",
                        "styled prop-free inside a single soft pool of light fading gently toward the edges",
                    ],
                    [
                        "in a clean neutral pure-white palette",
                        "in a bright, airy high-key palette",
                        "in a white palette with the faintest cool-grey shadow tones",
                    ],
                    "colored background, gradient, props, messy overlapping shadows, color cast",
                    Selling,
                    StudioLights
                )
            ),
            new(
                "studio-gradient",
                SceneCategory.Studio,
                "Gradient Sweep",
                "A smooth studio gradient — from quiet grey to rich duotones.",
                20,
                MakeContent(
                    "a smooth seamless studio gradient sweep with a subtle grounding shadow",
                    [
                        "styled perfectly minimal and prop-free on the smooth gradient",
                        "styled prop-free with the gradient's darkest tone closing the top of the frame",
                        "styled prop-free on a barely-visible clear acrylic block, the gradient behind",
                        "styled prop-free with a soft floor reflection meeting the gradient",
                    ],
                    [
                        "in a neutral light-to-mid grey gradient palette",
                        "in a deep navy-to-silver duotone gradient palette",
                        "in a rose-gold-to-cream duotone gradient palette",
                        "in a charcoal-to-pearl gradient palette",
                    ],
                    "banding, blown highlights, busy texture, clutter",
                    [AiStudioChannel.Ecommerce, AiStudioChannel.Website, AiStudioChannel.InstagramFeed],
                    StudioLights
                )
            ),
            new(
                "studio-black",
                SceneCategory.Studio,
                "Black Contrast",
                "Matte dark ground, product punches forward — bold yet faithful.",
                30,
                MakeContent(
                    "a deep matte charcoal-black studio surface and backdrop, the piece clearly separated from the dark ground by a defined rim of light",
                    [
                        "styled perfectly minimal and prop-free, a fine rim of light separating the piece from the dark",
                        "styled prop-free inside one pool of light, the rest falling into darkness",
                        "styled prop-free on a low matte black block",
                        "styled prop-free with a faint breath of grey opening in the backdrop",
                    ],
                    [
                        "in a deep, moody low-key palette",
                        "in a black palette with a warm glow around the metal",
                        "in a black palette with one cool silver rim accent",
                    ],
                    "glossy mirror reflection, product lost in shadow, muddy dark blur, blown highlights",
                    [AiStudioChannel.Ecommerce, AiStudioChannel.InstagramFeed, AiStudioChannel.StoryReels],
                    StudioLights
                )
            ),
            new(
                "color-block",
                SceneCategory.Studio,
                "Bold Color Block",
                "One saturated jewel-tone drenching the whole set — campaign energy.",
                40,
                MakeContent(
                    "a bold, fully colour-drenched studio set — one saturated colour covering the seamless backdrop and floor alike, like a luxury brand campaign",
                    [
                        "styled perfectly minimal and prop-free",
                        "styled with one simple geometric block in the same colour as a riser",
                        "styled prop-free with a single hard-edged diagonal shadow crossing the backdrop",
                        "styled with a shallow round plinth in a matching tone",
                    ],
                    [
                        "in a deep burgundy jewel-tone palette",
                        "in a rich emerald-green palette",
                        "in a saturated turquoise palette",
                        "in a royal cobalt-blue palette",
                        "in a warm amber-honey palette",
                    ],
                    "neon glare, clashing colours, colour cast on the metal itself",
                    Social,
                    StudioLights
                )
            ),
            new(
                "pastel",
                SceneCategory.Studio,
                "Pastel Colour",
                "Clean pastel seamless backdrop — modern, youthful, scroll-stopping.",
                50,
                MakeContent(
                    "a clean solid pastel seamless backdrop with a matching soft shadow, modern and youthful",
                    [
                        "styled perfectly minimal and prop-free with a soft matching shadow",
                        "styled with one small ceramic form in a matching pastel tone",
                        "styled with two tiny geometric risers in complementary pastels",
                        "styled prop-free in broad soft light, a gentle deepening of tone in one corner",
                    ],
                    [
                        "in a soft powder-pink palette",
                        "in a gentle lilac palette",
                        "in a fresh mint palette",
                        "in a light sky-blue palette",
                        "in a warm butter-cream palette",
                    ],
                    "dark moody tones, neon, harsh clutter, busy background",
                    Social,
                    StudioLights
                )
            ),
            // ─── Premium surfaces (evidence: playbook §5.5) ──────────────────────────────────────────
            new(
                "marble",
                SceneCategory.Premium,
                "Marble",
                "Low-vein polished marble — cool and refined, ideal for diamonds.",
                60,
                MakeContent(
                    "a polished white marble slab with subtle low-density natural veining, the product clearly dominant",
                    [
                        "styled perfectly minimal and prop-free",
                        "styled with a second, smaller marble block as a low riser",
                        "styled with a soft out-of-focus architectural edge far behind",
                        "styled with one thin brass line inlaid in the marble, softly blurred",
                        "styled on a small round marble disc, a low stepped stage",
                    ],
                    [
                        "in a cool white-and-grey palette",
                        "in a warm ivory-marble palette",
                        "in a quiet greige palette drawn from the stone itself",
                    ],
                    "heavy busy veining competing with the product, cheap plastic look, colour cast",
                    Editorial,
                    AllLights
                )
            ),
            new(
                "podium",
                SceneCategory.Premium,
                "Podium & Pedestal",
                "The piece presented on a minimal display podium — gallery-like focus.",
                70,
                MakeContent(
                    "a minimal display podium — a small matte cylinder pedestal at the centre of a clean studio set — with the piece presented on top",
                    [
                        "styled with a single cylinder podium and nothing else",
                        "styled with two staggered podiums of different heights, the piece on the taller one",
                        "styled with a soft plaster arch rising behind the podium",
                        "styled with a square-cut stone plinth instead of the cylinder",
                    ],
                    [
                        "in a warm cream monochrome palette",
                        "in a muted terracotta palette",
                        "in a cool gallery-grey palette",
                        "in a soft sage palette",
                    ],
                    "cluttered set, podium edges cropped awkwardly, the piece dwarfed by the podium",
                    [
                        AiStudioChannel.InstagramFeed,
                        AiStudioChannel.Square,
                        AiStudioChannel.Magazine,
                        AiStudioChannel.Website,
                    ],
                    AllLights
                )
            ),
            new(
                "velvet",
                SceneCategory.Premium,
                "Velvet",
                "Rich smooth velvet — deep tones for diamonds, warm tones for gold.",
                80,
                MakeContent(
                    "rich smooth velvet draped as ground and backdrop, the pile catching gentle light",
                    [
                        "styled perfectly minimal and prop-free",
                        "styled with one soft velvet fold rising behind the piece",
                        "styled with the velvet pooling in gentle waves around a clear resting area",
                        "styled with a small velvet-covered riser lifting the piece",
                    ],
                    [
                        "in a deep black velvet palette",
                        "in a midnight-navy velvet palette",
                        "in a rich burgundy velvet palette",
                        "in a warm champagne velvet palette",
                    ],
                    "lint, fuzzy overpowering fabric, heavy wrinkles, the piece sinking into the pile",
                    [AiStudioChannel.Magazine, AiStudioChannel.InstagramFeed],
                    WarmLights
                )
            ),
            new(
                "silk",
                SceneCategory.Premium,
                "Silk & Satin",
                "Flowing silk folds, the sheen catching light — soft and opulent.",
                90,
                MakeContent(
                    "softly flowing silk and satin folds, the sheen catching gentle light, the jewelry the clear hero",
                    [
                        "styled perfectly minimal and prop-free",
                        "styled with one long silk fold cascading diagonally through the frame",
                        "styled with the satin gathered into a soft nest around the piece",
                        "styled with a second contrasting silk tone peeking from a corner, softly blurred",
                    ],
                    [
                        "in a champagne-and-ivory palette",
                        "in a soft blush palette",
                        "in a deep black-silk palette",
                        "in a pearl-white palette",
                    ],
                    "fabric covering the product, heavy wrinkles, cheap shiny polyester look",
                    Social,
                    WarmLights
                )
            ),
            new(
                "travertine",
                SceneCategory.Premium,
                "Travertine & Plaster",
                "Matte stone and soft plaster — the quiet 2026 gallery look.",
                100,
                MakeContent(
                    "matte travertine stone and soft lime-plaster textures arranged like a quiet gallery still life",
                    [
                        "styled with a second travertine block as a low riser",
                        "styled with a shallow plaster tray holding the piece",
                        "styled perfectly minimal and prop-free",
                        "styled with one broken-edged travertine fragment for organic contrast",
                    ],
                    [
                        "in a warm bone-white palette",
                        "in a soft sand-beige palette",
                        "in a pale putty palette with warm grey undertones",
                    ],
                    "glossy surfaces, busy texture, crumbling mess, colour cast",
                    Editorial,
                    AllLights
                )
            ),
            new(
                "mirror-black",
                SceneCategory.Premium,
                "Black Mirror",
                "Polished black acrylic with one crisp, controlled reflection.",
                110,
                MakeContent(
                    "a polished glossy black acrylic surface producing one crisp, controlled mirror reflection of the piece, fading into a dark backdrop",
                    [
                        "styled with zero props — one crisp, controlled mirror reflection and nothing else",
                        "styled prop-free with a thin horizon line of light far behind",
                        "styled with one narrow beam of light raking across the acrylic",
                        "styled with a fine streak of specular light running along the acrylic toward the piece",
                    ],
                    [
                        "in a sleek black palette with one cool highlight",
                        "in a black palette with a warm amber glow on the metal",
                        "in a graphite palette with silver accents",
                        "in a deep black palette with a champagne-gold reflection accent",
                    ],
                    "double or warped reflection confusing the product shape, smudges, dust, the piece lost in black",
                    [
                        AiStudioChannel.Magazine,
                        AiStudioChannel.InstagramFeed,
                        AiStudioChannel.StoryReels,
                        AiStudioChannel.Website,
                    ],
                    StudioLights
                )
            ),
            // ─── Natural (evidence: playbook §5.5) ───────────────────────────────────────────────────
            new(
                "wood",
                SceneCategory.Natural,
                "Natural Wood",
                "Warm wood grain — handcrafted mood, best for yellow gold.",
                120,
                MakeContent(
                    "a warm natural wood surface with soft organic grain and an understated handcrafted mood",
                    [
                        "styled perfectly minimal and prop-free",
                        "styled with a corner of natural linen cloth beside the piece",
                        "styled with one small unglazed ceramic bowl softly blurred behind",
                        "styled with a thin dark wood board as a low riser",
                    ],
                    ["in a warm honey-wood palette", "in a dark walnut palette", "in a pale oak-and-cream palette"],
                    "rustic clutter, knotty distracting grain, cold colour cast",
                    [AiStudioChannel.Square, AiStudioChannel.InstagramFeed],
                    WarmLights
                )
            ),
            new(
                "stone",
                SceneCategory.Natural,
                "Matte Stone",
                "A raw matte stone slab — mineral texture, organic weight.",
                130,
                MakeContent(
                    "a matte natural stone slab with soft mineral texture and organically broken edges",
                    [
                        "styled perfectly minimal and prop-free on the bare stone",
                        "styled with two flat stones stacked as a low natural stage",
                        "styled with one smooth river pebble beside the piece",
                        "styled with fine mineral dust texture softly visible in the foreground",
                    ],
                    [
                        "in a cool slate-grey palette",
                        "in a warm sandstone palette",
                        "in a deep basalt-charcoal palette",
                    ],
                    "sharp gravel clutter, wet-look stone, busy texture competing with the piece",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Magazine],
                    AllLights
                )
            ),
            new(
                "sand",
                SceneCategory.Natural,
                "Sand & Dunes",
                "Fine smooth sand with gentle ripples — warm, calm, sculptural.",
                140,
                MakeContent(
                    "fine smooth sand with gentle dune-like ripples, sculpted by light and shadow",
                    [
                        "styled with a single sweeping ripple line flowing toward the piece",
                        "styled with one smooth pale pebble half-buried nearby",
                        "styled with a small flat sandstone tile keeping the piece clean above the sand",
                        "styled prop-free, the rippled dunes throwing long sculptural shadows",
                    ],
                    ["in a warm beige palette", "in a sun-bleached ivory palette", "in a soft terracotta-sand palette"],
                    "footprints, shells and beach clutter, sand grains on the jewelry itself",
                    Social,
                    AllLights
                )
            ),
            new(
                "greenery",
                SceneCategory.Natural,
                "Greenery Bokeh",
                "Fresh foliage melting into soft bokeh behind a clean surface.",
                150,
                MakeContent(
                    "a clean pale surface with fresh green foliage softly blurred into a natural bokeh behind it",
                    [
                        "styled with a single fresh leaf laid beside the piece",
                        "styled with one fern frond arching softly overhead, out of focus",
                        "styled perfectly minimal, all greenery kept in the blurred background",
                        "styled with a few small eucalyptus sprigs at the frame's edge",
                    ],
                    [
                        "in a fresh green-and-white palette",
                        "in a deep botanical-green palette",
                        "in an airy spring palette with warm light accents",
                    ],
                    "leaves covering the product, busy jungle clutter, green colour cast on the metal",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Square],
                    WarmLights
                )
            ),
            new(
                "flowers",
                SceneCategory.Natural,
                "Fresh Flowers",
                "A few fresh blooms — soft, romantic, never crowding the piece.",
                160,
                MakeContent(
                    "a clean soft surface dressed with a few fresh soft-toned blooms and loose petals, no more than three, the jewelry clearly the hero",
                    [
                        "styled with a single open rose beside the piece",
                        "styled with a few loose petals scattered sparsely around",
                        "styled with one small bloom cluster softly blurred behind",
                        "styled with a single stem laid diagonally, flower away from the piece",
                    ],
                    [
                        "in a blush-pink-and-cream palette",
                        "in a white-on-white floral palette",
                        "in a soft peach palette",
                    ],
                    "wilted flowers, overcrowded florals, flowers covering the product",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Square],
                    WarmLights
                )
            ),
            new(
                "botanical",
                SceneCategory.Natural,
                "Dried Botanicals",
                "Lavender, pampas and wheat stems styled sparsely — warm and calm.",
                170,
                MakeContent(
                    "a neutral textured ground styled sparsely with dried botanicals — lavender sprigs, pampas or wheat stems",
                    [
                        "styled with one lavender sprig laid beside the piece",
                        "styled with a soft pampas plume blurred at the frame's edge",
                        "styled with two crossed wheat stems behind the piece",
                        "styled with a single dried eucalyptus branch, softly out of focus",
                        "styled with a sprig of dried gypsophila entering from a corner",
                    ],
                    [
                        "in a dusty lavender-and-oat palette",
                        "in a warm wheat-and-cream palette",
                        "in a muted sepia palette",
                    ],
                    "brittle clutter, dust, stems overpowering or covering the piece",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Square],
                    WarmLights
                )
            ),
            new(
                "water",
                SceneCategory.Natural,
                "Still Water",
                "A shallow still water surface with soft ripples and light play.",
                180,
                MakeContent(
                    "a shallow, still water surface over a pale ground, with soft concentric ripples and gentle caustic light patterns",
                    [
                        "styled with a single water drop frozen mid-air just before touching the surface nearby",
                        "styled with one ring of ripples spreading from a single fallen drop nearby",
                        "styled with soft caustic light patterns dancing on the ground below the water",
                        "styled with a second pale stone visible beneath the surface, softly refracted",
                    ],
                    [
                        "in a cool aqua palette",
                        "in a pale blue-and-silver palette",
                        "in a warm shallow-lagoon palette",
                        "in a soft seafoam-and-pearl palette",
                    ],
                    "the jewelry submerged or wet-looking, splashes covering the piece, murky water",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.StoryReels],
                    StudioLights,
                    // Scene-owned placements: every card gives the piece a dry stage — the type pool's
                    // "lying flat on the surface" would lay it in the water.
                    [
                        "resting on a barely-submerged pale stone tile, perfectly dry just above the mirror-calm water",
                        "resting on a smooth flat stone rising just above the waterline",
                        "resting on a slim pale ceramic pedestal emerging from the shallow water",
                        "resting centred on a dry pale stone disc, soft ripples radiating around it",
                    ]
                )
            ),
            // ─── Context, no humans (evidence: playbook §5.5; levitation is user-chosen, never default) ─
            new(
                "gift-box",
                SceneCategory.Context,
                "Gift Box",
                "An opened premium gift box — the moment of giving, without the giver.",
                190,
                MakeContent(
                    "a premium jewelry gift box on a softly styled tabletop, the box a quiet supporting stage for the piece",
                    [
                        "styled with just the box and the piece — the box open, its velvet cushion catching the light",
                        "styled with the box closed, standing like a low pedestal",
                        "styled with the lid removed and set beside the box, the interior visible",
                        "styled with the box closed, a satin ribbon bow about a third of the box's width",
                        "styled with silk pooling gently beneath the box",
                        "styled with a single white flower resting beside the box",
                        "styled with a sprig of dried gypsophila entering from a corner over pooled silk",
                    ],
                    [
                        "in a warm cream monochrome palette",
                        "in a champagne-and-ivory palette",
                        "in a deep forest-green-and-gold palette",
                        "in a black-and-gold palette",
                    ],
                    "brand names or logos on the box, text, cluttered wrapping, the box overwhelming the piece",
                    Social,
                    WarmLights
                )
            ),
            new(
                "vanity",
                SceneCategory.Context,
                "Ceramic Dish & Vanity",
                "A small ceramic dish on an elegant vanity — a quiet morning ritual.",
                200,
                MakeContent(
                    "a small ceramic jewelry dish on an elegant vanity tabletop, styled like a quiet morning ritual",
                    [
                        "styled with a corner of soft linen cloth under the ceramic dish",
                        "styled with the dish set on a round mirror tray, one controlled reflection",
                        "styled with a frosted-glass bottle softly blurred in the background",
                        "styled with a second, empty dish stacked slightly askew",
                        "styled with soft morning window-light stripes across the surface, the piece in clear light",
                    ],
                    ["in a warm cream palette", "in a soft sage-and-ivory palette", "in a muted terracotta palette"],
                    "bathroom clutter, brand labels, busy props, the dish swallowing the piece",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Square],
                    WarmLights
                )
            ),
            new(
                "boutique",
                SceneCategory.Context,
                "Boutique Display",
                "A glass display shelf with a softly lit jewelry store blurred behind.",
                210,
                MakeContent(
                    "a glass boutique display shelf with a softly lit, out-of-focus jewelry-store interior glowing behind it",
                    [
                        "styled with a small clear glass riser at the centre of the shelf",
                        "styled with a fine leather display pad on the glass",
                        "styled with a small suede display wedge, the jeweler's classic stand",
                        "styled perfectly minimal on the bare glass",
                        "styled with warm spotlights from the ceiling pooling on the shelf",
                    ],
                    [
                        "in a warm boutique-amber palette",
                        "in a cool gallery-white palette",
                        "in a deep charcoal palette with warm highlights",
                    ],
                    "other jewelry pieces in focus, reflections of people, price tags, any text",
                    [AiStudioChannel.Website, AiStudioChannel.Magazine, AiStudioChannel.Ecommerce],
                    StudioLights
                )
            ),
            new(
                "levitation",
                SceneCategory.Context,
                "Levitation",
                "The piece floating over a clean surface, one sharp deliberate shadow below — pure editorial.",
                220,
                MakeContent(
                    "a clean minimal studio surface with the piece floating a few centimetres above it, casting one sharp, deliberate shadow directly below — a controlled editorial levitation",
                    [
                        "styled perfectly minimal and prop-free",
                        "styled with a low clear acrylic riser hinted beneath, nearly invisible",
                        "styled with one bold geometric shadow shape cast across the backdrop",
                        "styled with one small stone cube resting on the surface nearby, grounding the composition",
                    ],
                    [
                        "in a bone-white palette",
                        "in a warm grey palette",
                        "in a single bold accent-colour palette",
                        "in a pale stone-grey palette with one warm highlight",
                    ],
                    "visible cables or supports, multiple confusing shadows, the piece tilted unnaturally",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.StoryReels, AiStudioChannel.Magazine],
                    // Hard shadow is the levitation signature — it leads as the default.
                    [LightMode.HardShadow, LightMode.SoftStudio],
                    // Scene-owned placements: floating IS the scene — the type pool's lying/leaning poses
                    // would contradict it. The scene sentence already casts the shadow.
                    [
                        "floating perfectly level a few centimetres above the surface",
                        "floating at a gentle, deliberate tilt, one edge slightly higher",
                        "floating a few centimetres above a low block riser of the scene",
                        "floating just above the surface, seen from a slightly low, monumental angle",
                    ]
                )
            ),
            // ─── Seasonal — the Turkish jewelry sales calendar; no competitor ships these ──────────────
            new(
                "valentines",
                SceneCategory.Seasonal,
                "Valentine's Day",
                "Warm romance with restrained deep-red accents — never kitsch.",
                230,
                MakeContent(
                    "a warm, romantic tabletop scene with restrained deep-red accents, styled like an intimate Valentine's gift moment",
                    [
                        "styled with a single deep-red rose laid beside the piece",
                        "styled with a few scattered rose petals, sparse and deliberate",
                        "styled with a narrow red silk ribbon trailing through the frame",
                        "styled perfectly minimal, the romance carried by tone alone",
                        "styled as a dark romantic still life — near-black surroundings, one warm pool of light, velvet texture",
                    ],
                    [
                        "in a soft red-and-cream palette",
                        "in a blush-rose palette",
                        "in a deep burgundy-and-champagne palette",
                        "in a deep near-black palette with rich crimson accents",
                    ],
                    "kitsch hearts everywhere, glitter, text, overcrowded props, red colour cast on the metal",
                    Social,
                    WarmLights
                )
            ),
            new(
                "winter",
                SceneCategory.Seasonal,
                "New Year & Winter",
                "Cozy festive sparkle with gentle bokeh lights — season, not religion.",
                240,
                MakeContent(
                    "a cozy festive winter scene with warm bokeh string lights glowing far behind and a hint of seasonal sparkle",
                    [
                        "styled with fine gold bokeh lights blurred deep in the background",
                        "styled with one frosted-glass ornament softly out of focus beside the piece",
                        "styled with a small pine sprig at the frame's edge",
                        "styled perfectly minimal, the festivity carried by the glow alone",
                    ],
                    [
                        "in a deep green-and-gold palette",
                        "in a silver-and-white winter palette",
                        "in a midnight-blue palette with warm light accents",
                    ],
                    "snow on the jewelry itself, holiday kitsch, religious symbols, text",
                    Social,
                    WarmLights
                )
            ),
            new(
                "mothers-day",
                SceneCategory.Seasonal,
                "Mother's Day",
                "Tender spring morning light and delicate blooms — soft gratitude.",
                250,
                MakeContent(
                    "a tender spring scene in soft morning light, a pale tabletop dressed with delicate seasonal blooms",
                    [
                        "styled with a single tulip laid beside the piece",
                        "styled with one open peony softly blurred behind",
                        "styled with a few ranunculus buds scattered sparsely",
                        "styled with a small blank folded note card resting nearby",
                    ],
                    [
                        "in a soft pastel-pink palette",
                        "in a cream-and-lilac palette",
                        "in a warm ivory palette with fresh green accents",
                    ],
                    "any visible writing or lettering, cluttered florals, wilted flowers",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Square],
                    WarmLights
                )
            ),
            new(
                "bridal",
                SceneCategory.Seasonal,
                "Wedding & Bridal",
                "Soft white textures — tulle, lace, silk — for the bridal moment.",
                260,
                MakeContent(
                    "an elegant bridal scene of soft white textures — tulle, lace or silk — arranged gently around a clean pale surface",
                    [
                        "styled with a fine lace edge entering one side of the frame",
                        "styled with a loosely knotted white satin ribbon beside the piece",
                        "styled with a soft cloud of tulle blurred behind the piece",
                        "styled with a single sprig of lily of the valley laid nearby",
                    ],
                    ["in a pure white-on-white palette", "in a champagne-ivory palette", "in a blush-white palette"],
                    "fabric covering the product, busy lace overpowering the piece, text",
                    [AiStudioChannel.InstagramFeed, AiStudioChannel.Magazine, AiStudioChannel.Square],
                    WarmLights
                )
            ),
        ];

    [LoggerMessage(LogLevel.Information, "Seeded AI Studio scene tiles: {Added} added, {Updated} content-synced")]
    private static partial void LogScenesSeeded(ILogger logger, int added, int updated);

    [LoggerMessage(LogLevel.Information, "AI Studio scene tiles already seeded; skipping")]
    private static partial void LogScenesAlreadyExist(ILogger logger);
}

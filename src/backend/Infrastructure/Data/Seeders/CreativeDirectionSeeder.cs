using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the AI Studio creative direction catalog: 10 jeweler-facing concrete-presentation directions plus
/// the hidden <c>auto</c> provenance record. Directions dropped from the catalog (see
/// <see cref="RemovedKeys"/>) are hard-deleted on seed — safe pre-launch, no production assets depend on
/// them. Idempotent by <c>Key</c>.
/// <para><b>Content is code-owned, the active flag is admin-owned.</b> There is no API to edit a direction's
/// wording, so every run re-syncs the content of existing rows from this file — that is what lets
/// <c>CreativeDirectionCatalogTests</c> assert the literals here and still be asserting what production
/// prompts with. <c>IsActive</c> is the one field a SuperAdmin does own (the toggle on
/// <c>/platform/ai-studio-directions</c>), so it is set only on insert and never touched again.</para>
/// </summary>
public static partial class CreativeDirectionSeeder
{

    /// <summary>One row of the catalog. A named record rather than the 9-wide tuple this used to be: five of the
    /// nine members are strings, so the compiler could only ever catch a wrong TYPE, never a wrong ORDER — two
    /// adjacent strings (Desc/Sentence/Avoid) were silently transposable in every new entry. Constructed with
    /// named arguments below, so a misplaced field is visible at the call site.</summary>
    public sealed record CreativeDirectionSeed(
        string Key,
        string Name,
        string Desc,
        bool Active,
        int Sort,
        string Sentence,
        string Avoid,
        SurfaceMode Surface,
        SubjectScale Scale
    );

    // Public so the catalog's invariants (no duplicate keys, non-empty Sentence/Avoid, active/retired flags)
    // can be asserted in tests without booting a DbContext. The data is not sensitive.
    public static IReadOnlyList<CreativeDirectionSeed> Catalog() =>
        [
            new(
                Key: "auto",
                Name: "Auto",
                Desc: "Safe automatic direction chosen to suit the product.",
                Active: false,
                Sort: 0,
                // Reads inside "The setting is {Sentence}." — so it names a place, never repeats the word "setting".
                Sentence: "a clean, premium studio that flatters the piece",
                Avoid: "clutter, distracting props, colour cast",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                Key: "white-packshot",
                Name: "White Packshot",
                Desc: "Pure white background, no props — the marketplace-ready catalog shot.",
                Active: true,
                Sort: 10,
                // Purely positive. This sentence is glued verbatim into the image prompt, and it used to carry four
                // negatives ("no surface … no pedestal, no table and no grounding or contact shadow") — the exact
                // shape that made gift-box render the ribbons its avoid list forbade, since the model has no
                // negative vector and simply reads the nouns. The absence is stated once, positively, by the
                // SurfaceMode.Seamless clause the composer picks; saying it twice only re-seeded the words.
                Sentence: "a pure white seamless studio background, the jewelry floating cleanly on unbroken white as a crisp e-commerce cutout",
                Avoid: "any surface, pedestal or table under the piece, grounding or contact shadow, reflections, props, coloured or gradient backgrounds, harsh shadows",
                Surface: SurfaceMode.Seamless,
                // The marketplace listing shot: Amazon rejects a main image under 85% frame fill and Google
                // Merchant wants 75–90%, so here "large" is the requirement, not the oversizing bug.
                Scale: SubjectScale.Fill
            ),
            new(
                Key: "soft-studio",
                Name: "Soft Studio",
                Desc: "Neutral studio, soft light, subtle shadow — premium but simple.",
                Active: true,
                Sort: 20,
                Sentence: "a tangible soft neutral studio surface with subtle tonal warmth, the piece resting on it under gentle diffused light that casts a soft contact shadow where the piece meets the surface",
                Avoid: "pure white cut-out look, floating with no surface, missing contact shadow, harsh shadows, colour cast, clutter, competing props",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                Key: "marble-stone",
                Name: "Marble & Stone",
                Desc: "The piece on a marble or stone slab — architectural and premium.",
                Active: true,
                Sort: 30,
                Sentence: "a polished marble or natural stone slab catching a soft reflection",
                Avoid: "busy veining competing with the piece, cheap plastic look",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                // Measured pile-up, fixed on this row and nowhere else: 14 production plans on this direction
                // averaged 3.0 textile mentions EACH (9 of them three or more) and the renders came back as beds
                // of cloth with the piece bedded in the folds. Two contributors, one lever each — and they land
                // on different channels, so their effects stay separately readable.
                //
                // 1. SENTENCE — the menu is gone. It read "silk, satin or velvet fabric", and this sentence
                //    travels VERBATIM into the image prompt. An image model resolves "or" no better than it
                //    resolves "not": the negative-list lesson (a trailing "Avoid ribbons" put ribbons INTO the
                //    scene) is the same failure wearing the other face — three material nouns become three
                //    materials. Asset 305 is the proof: its plan chose silk on all three axes, yet the frame
                //    also held satin and velvet, so the extra materials came from here, not the plan.
                //    Naming no specific cloth costs nothing: the plan's `surface` still names the concrete one
                //    ("smooth silk sweep"), it just reaches the model ONCE — and because that axis must diverge
                //    per variation (contract rule 2), silk/velvet/satin now vary BETWEEN frames instead of
                //    stacking inside one.
                // 2. AVOID — the plan's own three cloth OBJECTS (concept "silk drape cradle" + surface "silk
                //    sweep" + prop "silk cushion") are the other half, and the sentence cannot touch them. This
                //    list can: contract rule 9 binds the planner to it, and the avoid list is deliberately never
                //    sent to the image model (DirectionComposerTests asserts that), so a negative is safe here —
                //    the planner is an LLM and negates fine. A general "one textile per scene" rule was drafted
                //    for the planner contract and reverted: it would have bound all eleven directions to fix
                //    one, and broken gift-box's suede box on a cloth table and dark-luxury's velvet-on-velvet.
                //
                // Still open, same defect class, deliberately untouched until this one is measured: the "or"
                // menus in dark-luxury ("black stone, glass or velvet"), gift-box ("suede or velvet", plus a
                // second menu over the box's open/closed state), marble-stone and natural-organic. Baseline to
                // beat here: 3.0 textile mentions per plan.
                Key: "fabric-silk",
                Name: "Fabric & Silk",
                Desc: "On draped silk or velvet — soft, warm, gift-like. Great for necklaces.",
                Active: true,
                Sort: 40,
                Sentence: "one soft fall of draped textile in warm neutral tones",
                Avoid: "wrinkled or cheap-looking fabric, garish colour, a second layer of cloth stacked on the first, a fabric prop resting on a fabric surface, pillows or cushions piled under the piece",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                // "Gift" language (gift box, the giving moment) reliably summons ribbons, bows and wrap — the
                // boutique presentation box the jeweler actually ships in has none of that. The key stays
                // `gift-box` so existing assets' recipe provenance still resolves; only the world changed.
                Key: "gift-box",
                Name: "Jewelry Box",
                Desc: "In or on a suede or velvet presentation box.",
                Active: true,
                Sort: 50,
                // Three placements, stated as equals: an open lid is the stock-photo default the model falls back
                // to unprompted, so leading with "in it" made every variation an open case. Naming the closed-lid
                // and beside-the-box options gives the planner real material for its no-repeating-scene rule.
                // Leather is out: it pulled the whole scene toward tan/cognac hide and rustic surfaces, which is a
                // different (and off-brand) world from the boutique presentation box. Suede and velvet are what a
                // jeweler's own box is actually lined in.
                Sentence: "a premium suede or velvet jewelry box — the piece resting on its closed lid, laid beside the box, or set inside it",
                // "cluttered props" named the word "props" in a list the planner scans for prop bans, so it read
                // as one and returned "no props" on every plan. The bar is clutter, not props — say that instead.
                //
                // The last two entries answer measurements on this direction's 40 production plans.
                //   * The SURFACE entry: rule 10 already forbids naming a container's inside as the scene's plane
                //     ("leaves the container itself resting on nothing, so it renders skewed and unplaceable"),
                //     and this is the one direction whose world contains a container — so it is the only one that
                //     can break the rule, and it broke it in over half its plans: "luxury velvet interior",
                //     "crushed velvet box lining", "suede-lined interior", "matte suede lid", "polished leather
                //     lid". The plans that got it right named a real plane and the box sits properly:
                //     "brushed oak tabletop", "matte stone slab", "polished walnut tabletop". Strengthening rule
                //     10 globally would be the wrong altitude — ten other directions have no container to
                //     mis-describe — so the guard binds here, the same way fabric-silk's layering does.
                //   * LEATHER: the sentence dropped it deliberately (it dragged the whole scene toward tan/cognac
                //     hide, see above), but removing the word only stopped the sentence naming it — the planner
                //     kept reaching for it anyway, six plans deep ("polished leather lid", "matte pebble leather",
                //     "smooth leather pad", "open dark-brown leather box"). A sentence cannot forbid; this list can.
                // Both are stated as the specific wrong ANSWER rather than as a category, because of the failure
                // recorded above: naming a category ("props") made the planner abandon the whole axis.
                Avoid: "ribbons, bows, gift wrap, festive or childish decoration, clutter that crowds or hides the piece, cheap packaging, the box's own interior lining or its lid named as the scene's surface, leather anywhere in the scene",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                Key: "dark-luxury",
                Name: "Dark & Dramatic",
                Desc: "Dark, dramatic backdrop with bold light — gold and gems pop.",
                Active: true,
                Sort: 60,
                Sentence: "a deep dark backdrop of black stone, glass or velvet under dramatic directional light",
                Avoid: "muddy shadows that hide the piece, cheap plastic look",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                Key: "bold-color",
                Name: "Bold Color",
                Desc: "A confident solid-colour backdrop — modern campaign energy.",
                Active: true,
                Sort: 70,
                // Grounded orders the piece to rest "on the described surface" with a contact shadow — but this
                // sentence used to describe only a BACKDROP, naming no surface for that clause to act on. A
                // seamless colour sweep is the actual studio answer: one unbroken colour curving from the back
                // wall down into the floor the piece stands on, so the clause and the world finally agree.
                Sentence: "a bold, saturated single-colour sweep curving from backdrop down into the floor beneath the piece",
                Avoid: "muddy tones, busy patterns competing with the piece",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                Key: "natural-organic",
                Name: "Natural & Botanical",
                Desc: "Wood, greenery or raw stone — organic and warm.",
                Active: true,
                Sort: 80,
                Sentence: "a natural organic setting of wood, greenery or raw stone in warm light",
                Avoid: "artificial plastic look, cluttered foliage covering the piece",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Balanced
            ),
            new(
                // This row has now named the wrong thing twice. First it named a COMPOSITION ("a styled editorial
                // composition with generous negative space") — the planner's own axis, not a setting, so the image
                // model got no place to build. The replacement named a place but the wrong one: "a spare,
                // gallery-like set — one clean surface under a wide open field of light" is soft-studio's world
                // with a bigger margin. Put the two sentences side by side and the only difference left was
                // SubjectScale, so the jeweler who picked "Editorial" was paying for Soft Studio, zoomed out.
                //
                // What editorial actually trades in is MOOD, and its carrier is light: directional, from low and
                // to one side, laying a shadow that has a shape. Emptiness is a side effect of the medium (the
                // magazine sets type in it), never the promise — which is why leading with emptiness produced a
                // catalog frame every time.
                //
                // Measured on the six production plans of 2026-08-17 (assets 322-327, jobs 178-180):
                //   * FOUR of six plans already said "no props". So the suspicion that the composer's SceneStyling
                //     clause forces props into this direction was WRONG — the planner behaves here, and no shared
                //     clause needed touching.
                //   * The image model sometimes builds a raised block out of the plan's surface word — "slab"
                //     did it in 326 and 327 while "sweep" (322, 324) stayed flat. This was once treated as a
                //     defect and fought with extra words in the Sentence ("broad", "across the plane"), which is
                //     what pinned every later frame to the floor. It is NOT a defect: how high the piece sits is
                //     the models' call, and rule 10 already allows a pedestal so long as `surface` names what it
                //     stands on (asset 325 — a cream box on a stone table — is a properly grounded editorial
                //     frame). Nothing in the Sentence fights it any more.
                //   * 326's plan asked for ACRYLIC and the frame came back reading as a 3D render: acrylic has no
                //     texture for a raking light to find. Named here the way gift-box names leather — a sentence
                //     can only stop ITSELF saying a word, and the planner kept reaching for it.
                //   * 322 rendered a glass sheet and a stone its plan never ordered (it ordered one low plinth),
                //     so the clutter bar stays — phrased as clutter, never as the bare token "props", which is the
                //     planner's ban signal for the whole axis (the gift-box measurement, guarded by a test).
                //
                // Scale stays Airy on purpose. It is the one lever whose effect would confound the sentence's, and
                // a catalog test reserves Airy for this row. Watch 327 though: Airy already took the piece to
                // roughly a fifth of the frame there and the bead facets began to soften. If that repeats, Scale
                // is the NEXT lever, moved alone.
                //
                // Not attempted here, deliberately: editorial's other half is scale contrast (a macro frame beside
                // a wide one) and negative space banked to ONE side for type. Both live in shared composer clauses
                // — the angle budget anchors every frame to the piece's own photograph, and Reframe orders "clear
                // even margin on every side". Either change would bind all eleven directions to fix one.
                Key: "editorial",
                // The KEY stays `editorial` — it is provenance on every asset already rendered with it, and the
                // playbook, the catalog tests and the composer all speak it. Only the NAME is plain language:
                // "editorial" is a photographer's word, and a jeweler reading a scene picker is not one.
                Name: "Magazine Shot",
                Desc: "Magazine page: a raw matte surface, hard side light, a patterned shadow across it.",
                Active: true,
                Sort: 90,
                // Short on purpose, and the shortness is the fix. Every earlier version was a DEVICE LIST — a raw
                // matte surface, a single low raking light, a gobo pattern thrown across a broad plane — each
                // device added to cure one measured defect, and each one correct on its own. Together they left
                // the planner nothing to decide. This text is glued VERBATIM into all four prompts of a set, so
                // anything specific in it is specified for the whole set at once: the six axes could still
                // diverge, but only inside a frame that was already fully described. That is why every editorial
                // set came back as four takes on one picture.
                //
                // "Editorial" carries the genre on its own in both models — this is exactly the knowledge they
                // have and we do not. What the surface is made of, how the light falls, whether anything is
                // raised, where the piece sits: all of that is the plan's job, on axes rule 2 forces to differ.
                // That is also what DirectionSentence has always been documented to be — a world, not a recipe.
                //
                // "raking" is the one word that survives, and only because of a measured collapse: this row and
                // soft-studio merged into the same look TWICE, and LIGHT is the axis that separates them. A
                // catalog test pins "raking" here against soft-studio's "diffused". Drop it and they are one row.
                Sentence: "a magazine editorial still-life under hard raking light",
                // Read by the planner only (never by the image model — DirectionComposerTests asserts it), so
                // negatives are safe here. Every entry names a specific wrong answer on an axis the planner
                // actually OWNS — lighting, palette, propApproach, surface material. Drifts the planner did not
                // commit (the invented pedestal above) are fixed in the Sentence instead; banning them here would
                // only cost the planner a word that contract rule 10 blesses.
                // The pattern entry is conditional and stays even though the Sentence no longer orders a pattern:
                // WHEN the plan's lighting throws one, it belongs on the plane, not on the piece — a stripe across
                // the bracelet hides beads and flattens a tri-colour piece to two. It costs nothing on the frames
                // that have no pattern, and it is the only place this can be said, since the planner owns lighting.
                Avoid: "clutter that crowds or hides the piece, flat even fill light with no cast shadow, the shadow pattern falling across the piece itself and darkening it, acrylic or glossy machine-made panels",
                Surface: SurfaceMode.Grounded,
                Scale: SubjectScale.Airy
            ),
            new(
                // The one direction whose whole promise is an unexpected take, so the concept — not the catalog —
                // decides whether the piece rests or deliberately levitates.
                Key: "surprise-me",
                Name: "Surprise Me",
                Desc: "A bolder, unexpected take — the model's own interpretation.",
                Active: true,
                Sort: 100,
                // Describes the WORLD, not the process. "…the model designs freely" was an instruction about who
                // decides, addressed to an image model that only renders what it is shown described.
                //
                // The trailing clause names what that world is BUILT FROM, and it is the only guard here —
                // nothing is banned. Measured across six plans (assets 328-331, 352-353): four invented a
                // MATERIAL (hand-dyed silk, volcanic slate, basalt slab, hand-tinted tile) and the frame stayed
                // about the piece; two invented a PLACE that already has a trade of its own — "artisan loom
                // atelier" and "miniature lunar market" — and that trade's tools walked in with it: a sewing
                // needle and thread spools in one, signage reading "LUNAR MARKET COLLECTOR'S ITEM 001" in the
                // other. The signage is the tell. EndGuard forbids text outright and still lost, because a
                // market positively implies a sign and there is no negative vector to cancel it.
                //
                // Naming those places in Avoid is unwinnable: ban the loom and the butcher's shop is still
                // there, ban that and the patisserie is. Every ban also costs range, which is the one thing
                // this direction sells. Naming the AXIS instead retires all of them at once without naming
                // any — none of them is a material — and costs nothing, because materials do not run out
                // (wet stone, smoked glass, oxidised brass, poured resin) where premium themed locations are
                // few and turn cliché fast.
                Sentence: "an original, striking premium world invented for this piece from fine materials, surfaces and light",
                Avoid: "generic backdrops, safe clichés",
                Surface: SurfaceMode.ConceptLed,
                Scale: SubjectScale.Balanced
            ),
        ];

    // Direction keys dropped from the catalog entirely. Hard-deleted from the DB on seed (pre-launch — no
    // production assets depend on them for reproduce, so provenance is not a concern). Idempotent: a no-op
    // once they're gone. Remove this list once every environment is known-clean.
    private static readonly string[] RemovedKeys = ["clean-studio", "soft-romantic", "gift-celebration"];

    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        // Hard-delete directions removed from the catalog (pre-launch cleanup; no reproduce provenance to keep).
        var removed = await context
            .CreativeDirections.Where(d => RemovedKeys.Contains(d.Key))
            .ExecuteDeleteAsync();
        if (removed > 0)
            LogDirectionsRemoved(logger, removed);

        var existing = await context.CreativeDirections.ToDictionaryAsync(d => d.Key, StringComparer.Ordinal);

        var added = 0;
        var updated = 0;
        foreach (var seed in Catalog())
        {
            var (key, name, desc, active, sort, sentence, avoid, surface, scale) = seed;
            if (existing.TryGetValue(key, out var direction))
            {
                // Content only — `active` is deliberately not applied here. Re-applying it would undo the
                // SuperAdmin's toggle on the next restart, and silently: nothing in the UI reports it.
                direction.Update(name, desc, sort, sentence, avoid, surface, scale);
                updated++;
                continue;
            }

            var created = CreativeDirection.Create(key, name, desc, sort, sentence, avoid, surface, scale);
            if (!active)
                created.Deactivate();
            context.CreativeDirections.Add(created);
            added++;
        }

        if (added > 0 || updated > 0)
        {
            await context.SaveChangesAsync();
            LogDirectionsSeeded(logger, added, updated);
        }
        else
        {
            LogDirectionsAlreadyExist(logger);
        }
    }

    [LoggerMessage(LogLevel.Information, "Seeded AI Studio creative directions: {Added} added, {Updated} content-synced")]
    private static partial void LogDirectionsSeeded(ILogger logger, int added, int updated);

    [LoggerMessage(LogLevel.Information, "AI Studio creative directions already seeded; skipping")]
    private static partial void LogDirectionsAlreadyExist(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Removed {Count} superseded AI Studio creative directions")]
    private static partial void LogDirectionsRemoved(ILogger logger, int count);
}

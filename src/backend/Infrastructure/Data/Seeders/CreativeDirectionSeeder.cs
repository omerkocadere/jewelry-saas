using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds the AI Studio creative direction catalog: 10 jeweler-facing concrete-presentation directions plus
/// the hidden <c>auto</c> provenance record. Directions dropped from the catalog (see
/// <see cref="RemovedKeys"/>) are hard-deleted on seed — safe pre-launch, no production assets depend on
/// them. Idempotent by
/// <c>Key</c>. While <see cref="SyncExistingContent"/> is true, existing rows are content-synced from code;
/// once false, the seeder is insert-only and SuperAdmin edits are never overwritten.
/// </summary>
public static partial class CreativeDirectionSeeder
{
    // One-shot pre-launch sync: existing directions are updated from code by key. Flip to false once catalog
    // v1 ships — then the seeder is insert-only and SuperAdmin edits are never overwritten.
    private static readonly bool SyncExistingContent = true;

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
                Key: "fabric-silk",
                Name: "Fabric & Silk",
                Desc: "On draped silk or velvet — soft, warm, gift-like. Great for necklaces.",
                Active: true,
                Sort: 40,
                Sentence: "softly draped silk, satin or velvet fabric in warm neutral tones",
                Avoid: "wrinkled or cheap-looking fabric, garish colour",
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
                Avoid: "ribbons, bows, gift wrap, festive or childish decoration, clutter that crowds or hides the piece, cheap packaging",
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
                Key: "editorial",
                Name: "Editorial",
                Desc: "Magazine-style composition with lots of empty space.",
                Active: true,
                Sort: 90,
                // Every other direction names a WORLD; this one used to name a composition ("a styled editorial
                // composition with generous negative space") — which is the planner's `composition` axis, not a
                // setting, so the image model was handed no place to build. The empty space it promises is carried
                // by SubjectScale.Airy below; the sentence's job is the room the piece stands in.
                Sentence: "a spare, gallery-like editorial set — one clean surface under a wide open field of light",
                Avoid: "clutter, props covering the piece",
                Surface: SurfaceMode.Grounded,
                // The one direction whose stated promise IS the empty space, so it goes smaller than the rest.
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
                Sentence: "an original, striking premium world invented for this piece",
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
                if (!SyncExistingContent)
                    continue;

                direction.Update(name, desc, sort, sentence, avoid, surface, scale);
                if (active)
                    direction.Activate();
                else
                    direction.Deactivate();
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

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

    // Public so the catalog's invariants (no duplicate keys, non-empty Sentence/Avoid, active/retired flags)
    // can be asserted in tests without booting a DbContext. The data is not sensitive.
    public static IReadOnlyList<(
        string Key,
        string Name,
        string Desc,
        bool Active,
        int Sort,
        string Sentence,
        string Avoid,
        SurfaceMode Surface
    )> Catalog() =>
        [
            (
                "auto",
                "Auto",
                "Safe automatic direction chosen to suit the product.",
                false,
                0,
                "a clean, premium studio setting that flatters the piece",
                "clutter, distracting props, colour cast",
                SurfaceMode.Grounded
            ),
            (
                "white-packshot",
                "White Packshot",
                "Pure white background, no props — the marketplace-ready catalog shot.",
                true,
                10,
                "a pure white seamless studio background with no surface beneath the piece — the jewelry floats cleanly on white as a crisp e-commerce cutout, with no pedestal, no table and no grounding or contact shadow",
                "any surface, pedestal or table under the piece, grounding or contact shadow, reflections, props, coloured or gradient backgrounds, harsh shadows",
                SurfaceMode.Seamless
            ),
            (
                "soft-studio",
                "Soft Studio",
                "Neutral studio, soft light, subtle shadow — premium but simple.",
                true,
                20,
                "a tangible soft neutral studio surface with subtle tonal warmth, the piece resting on it under gentle diffused light that casts a soft contact shadow where the piece meets the surface",
                "pure white cut-out look, floating with no surface, missing contact shadow, harsh shadows, colour cast, clutter, competing props",
                SurfaceMode.Grounded
            ),
            (
                "marble-stone",
                "Marble & Stone",
                "The piece on a marble or stone slab — architectural and premium.",
                true,
                30,
                "a polished marble or natural stone slab catching a soft reflection",
                "busy veining competing with the piece, cheap plastic look",
                SurfaceMode.Grounded
            ),
            (
                "fabric-silk",
                "Fabric & Silk",
                "On draped silk or velvet — soft, warm, gift-like. Great for necklaces.",
                true,
                40,
                "softly draped silk, satin or velvet fabric in warm neutral tones",
                "wrinkled or cheap-looking fabric, garish colour",
                SurfaceMode.Grounded
            ),
            (
                "gift-box",
                "Gift Box",
                "In or on an open velvet gift box — the giving moment.",
                true,
                50,
                "an open premium jewelry gift box lined with velvet, presented as a gift",
                "childish decoration, cluttered props, cheap packaging",
                SurfaceMode.Grounded
            ),
            (
                "dark-luxury",
                "Dark & Dramatic",
                "Dark, dramatic backdrop with bold light — gold and gems pop.",
                true,
                60,
                "a deep dark backdrop of black stone, glass or velvet under dramatic directional light",
                "muddy shadows that hide the piece, cheap plastic look",
                SurfaceMode.Grounded
            ),
            (
                "bold-color",
                "Bold Color",
                "A confident solid-colour backdrop — modern campaign energy.",
                true,
                70,
                "a bold, saturated single-colour backdrop",
                "muddy tones, busy patterns competing with the piece",
                SurfaceMode.Grounded
            ),
            (
                "natural-organic",
                "Natural & Botanical",
                "Wood, greenery or raw stone — organic and warm.",
                true,
                80,
                "a natural organic setting of wood, greenery or raw stone in warm light",
                "artificial plastic look, cluttered foliage covering the piece",
                SurfaceMode.Grounded
            ),
            (
                "editorial",
                "Editorial",
                "Magazine-style composition with lots of empty space.",
                true,
                90,
                "a styled editorial composition with generous negative space",
                "clutter, props covering the piece",
                SurfaceMode.Grounded
            ),
            (
                // The one direction whose whole promise is an unexpected take, so the concept — not the catalog —
                // decides whether the piece rests or deliberately levitates.
                "surprise-me",
                "Surprise Me",
                "A bolder, unexpected take — the model's own interpretation.",
                true,
                100,
                "an unexpected, striking premium setting the model designs freely",
                "generic backdrops, safe clichés",
                SurfaceMode.ConceptLed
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
        foreach (var (key, name, desc, active, sort, sentence, avoid, surface) in Catalog())
        {
            if (existing.TryGetValue(key, out var direction))
            {
                if (!SyncExistingContent)
                    continue;

                direction.Update(name, desc, sort, sentence, avoid, surface);
                if (active)
                    direction.Activate();
                else
                    direction.Deactivate();
                updated++;
                continue;
            }

            var created = CreativeDirection.Create(key, name, desc, sort, sentence, avoid, surface);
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

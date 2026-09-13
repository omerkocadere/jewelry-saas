using KuyumSmart.Domain.AiStudio.Studio.Directions;
using KuyumSmart.Infrastructure.Data.Seeders;

namespace KuyumSmart.Tests.AiStudio;

public class CreativeDirectionCatalogTests
{
    [Fact]
    public void Catalog_Has10ActiveDirections_PlusHiddenAuto_AndDropsOldVagueMoods()
    {
        var all = CreativeDirectionSeeder.Catalog();

        Assert.Equal(10, all.Count(d => d.Active)); // 10 jeweler-facing directions
        Assert.False(all.Single(d => d.Key == "auto").Active); // hidden provenance default

        // The old vague-mood directions are dropped from the catalog entirely (hard-deleted on seed).
        foreach (var dropped in new[] { "clean-studio", "soft-romantic", "gift-celebration" })
            Assert.DoesNotContain(all, d => d.Key == dropped);

        // The concrete presentations the rework introduces are present + active.
        foreach (var key in new[] { "white-packshot", "soft-studio", "marble-stone", "fabric-silk", "gift-box" })
            Assert.True(all.Single(d => d.Key == key).Active);
    }

    [Fact]
    public void Catalog_WhitePackshotAndSoftStudio_HoldDistinctSurfaceIdentities()
    {
        var all = CreativeDirectionSeeder.Catalog();
        var packshot = all.Single(d => d.Key == "white-packshot");
        var soft = all.Single(d => d.Key == "soft-studio");

        // The two "clean studio" directions must not collapse into the same look: packshot is the piece on a
        // pure-white background with nothing visible beneath it; soft-studio grounds the piece on a tangible
        // surface with a soft contact shadow. Guard the positive identity in each Sentence…
        Assert.Contains("pure-white", packshot.Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("contact shadow", soft.Sentence, StringComparison.OrdinalIgnoreCase);

        // …keep the packshot sentence free of negatives (it is glued verbatim into the image prompt, where a
        // negative seeds the noun it means to exclude)…
        Assert.DoesNotContain(" no ", packshot.Sentence, StringComparison.OrdinalIgnoreCase);

        // …and free of the words that described a clipped 3D render instead of a photograph. The planner echoed
        // them into every plan's concept and the renders came back synthetic (assets 477/478).
        Assert.DoesNotContain("float", packshot.Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cutout", packshot.Sentence, StringComparison.OrdinalIgnoreCase);

        // …and confirm each Avoid forbids the OTHER's signature, so the planner is pushed apart from both sides.
        Assert.Contains("tabletop", packshot.Avoid, StringComparison.OrdinalIgnoreCase); // packshot forbids a visible surface
        Assert.Contains("float", soft.Avoid, StringComparison.OrdinalIgnoreCase); // soft-studio forbids floating

        // The prose above is a hint; SurfaceMode is the binding fact the composer builds on, and they must agree.
        Assert.Equal(SurfaceMode.Seamless, packshot.Surface);
        Assert.Equal(SurfaceMode.Grounded, soft.Surface);
    }

    [Fact]
    public void Catalog_EditorialAndSoftStudio_HoldDistinctLightIdentities()
    {
        var all = CreativeDirectionSeeder.Catalog();
        var editorial = all.Single(d => d.Key == "editorial");
        var soft = all.Single(d => d.Key == "soft-studio");

        // These two collapsed into one look twice: editorial described "one clean surface under a wide open field
        // of light", which is soft-studio's world with a bigger margin, leaving SubjectScale as the only real
        // difference. Light is the axis that separates them, so guard the positive identity in each Sentence…
        Assert.Contains("raking", editorial.Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("diffused", soft.Sentence, StringComparison.OrdinalIgnoreCase);

        // …and confirm each Avoid forbids the OTHER's signature, so they are pushed apart from both sides.
        Assert.Contains("flat even fill light", editorial.Avoid, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("harsh shadows", soft.Avoid, StringComparison.OrdinalIgnoreCase);

        // A raking light only reads on a surface with texture to catch it. Measured: asset 326's plan chose an
        // "acrylic slab" and the frame came back looking like a 3D render — acrylic has nothing for the light to
        // find. The planner picks the surface material, so this ban is aimed at the axis that owns the defect.
        Assert.Contains("acrylic", editorial.Avoid, StringComparison.OrdinalIgnoreCase);

        // A pedestal is legitimate staging (asset 325), so it stays out of Avoid — the list only the planner
        // reads, and banning it there would punish the planner for a drift the image model committed.
        Assert.DoesNotContain("pedestal", editorial.Avoid, StringComparison.OrdinalIgnoreCase);

        // The patterned shadow is the device that earns the name "Editorial" — a gobo throwing blind slats, a
        // window frame or leaves across the plane. Without it this row produced one plain shadow of the piece and
        // read as ordinary product photography, so it must stay on the menu.
        //
        // The gobo is the planner's to choose now, not the Sentence's to order: welded in, it made one device
        // universal — the pattern varied between frames but its presence never did. This entry is conditional and
        // stays: it constrains WHERE a pattern falls when there is one (on the plane, never across the piece,
        // where a stripe hides beads and flattens a tri-colour piece to two) and costs nothing when there isn't.
        Assert.Contains("pattern falling across the piece", editorial.Avoid, StringComparison.OrdinalIgnoreCase);

        // The Sentence is glued verbatim into the image prompt, where a negative seeds the noun it means to
        // exclude — the packshot lesson. Keep this one free of them; the bans live in Avoid, which the image
        // model never sees.
        Assert.DoesNotContain(" no ", editorial.Sentence, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Catalog_OnlyPackshotIsSeamless_AndOnlySurpriseMeDefersToTheConcept()
    {
        var all = CreativeDirectionSeeder.Catalog();

        // Every scene-bearing direction grounds the piece. Seamless is the exception, not a soft default: it keeps
        // the whole field pure white with only a faint shadow beneath the piece, which is right for a marketplace
        // listing and wrong for a scene. ConceptLed is narrower still — reserved for the direction whose promise
        // IS the unexpected take.
        Assert.Equal(["white-packshot"], all.Where(d => d.Surface == SurfaceMode.Seamless).Select(d => d.Key));
        Assert.Equal(["surprise-me"], all.Where(d => d.Surface == SurfaceMode.ConceptLed).Select(d => d.Key));
    }

    [Fact]
    public void Catalog_OnlyPackshotFillsTheFrame_AndOnlyEditorialGoesAiry()
    {
        var all = CreativeDirectionSeeder.Catalog();

        // Fill (~85% of the frame) exists to satisfy the marketplace main-image rule — Amazon rejects a main
        // image under 85% and Google Merchant wants 75–90% — so it belongs to the packshot and nowhere else;
        // applying it to a scene direction is exactly the oversizing complaint. Airy is reserved for the one
        // direction whose stated promise is the empty space. Everything else stays Balanced.
        Assert.Equal(["white-packshot"], all.Where(d => d.Scale == SubjectScale.Fill).Select(d => d.Key));
        Assert.Equal(["editorial"], all.Where(d => d.Scale == SubjectScale.Airy).Select(d => d.Key));
    }

    [Fact]
    public void Catalog_OnlyPackshotBansPropsOutright_SoSceneDirectionsStayStyled()
    {
        var all = CreativeDirectionSeeder.Catalog();

        // The planner reads Avoid to decide every plan's propApproach, and a bare "props" entry is its ban
        // signal — the only direction that means it is the cutout packshot. A scene direction that leaks the
        // bare token gets "no props" on all four plans and renders an empty backdrop: gift-box's "cluttered
        // props" did exactly that. Scene directions must phrase the bar as clutter, not as props.
        var bansProps = all.Where(d =>
                d.Avoid.Split(',').Any(entry => entry.Trim().Equals("props", StringComparison.OrdinalIgnoreCase)))
            .Select(d => d.Key);

        Assert.Equal(["white-packshot"], bansProps);
    }

    [Fact]
    public void Catalog_HasNoDuplicateKeys_AndEveryDirectionHasSentenceAndAvoid()
    {
        var all = CreativeDirectionSeeder.Catalog();

        Assert.Equal(all.Count, all.Select(d => d.Key).Distinct().Count());
        Assert.All(
            all,
            d =>
            {
                Assert.False(string.IsNullOrWhiteSpace(d.Sentence), $"'{d.Key}' has an empty Sentence");
                Assert.False(string.IsNullOrWhiteSpace(d.Avoid), $"'{d.Key}' has an empty Avoid");
            }
        );
    }
}

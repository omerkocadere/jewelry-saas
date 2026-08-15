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

        // The two "clean studio" directions must not collapse into the same look: packshot is a surfaceless,
        // shadowless cutout floating on pure white; soft-studio grounds the piece on a tangible surface with a
        // soft contact shadow. Guard the positive identity in each Sentence…
        Assert.Contains("float", packshot.Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("contact shadow", soft.Sentence, StringComparison.OrdinalIgnoreCase);

        // …and keep the packshot sentence itself free of negatives. It is glued verbatim into the image prompt,
        // where "no pedestal, no table, no contact shadow" seeds those nouns instead of excluding them (the model
        // has no negative vector). The absence is stated once, positively, by the SurfaceMode.Seamless clause.
        Assert.DoesNotContain(" no ", packshot.Sentence, StringComparison.OrdinalIgnoreCase);

        // …and confirm each Avoid forbids the OTHER's signature, so the model is pushed apart from both sides.
        Assert.Contains("surface", packshot.Avoid, StringComparison.OrdinalIgnoreCase); // packshot forbids a surface
        Assert.Contains("float", soft.Avoid, StringComparison.OrdinalIgnoreCase); // soft-studio forbids floating

        // The prose above is a hint to the model; SurfaceMode is the binding fact the composer builds on. They
        // must agree — a packshot marked Grounded would put an ordered contact shadow next to an Avoid banning it.
        Assert.Equal(SurfaceMode.Seamless, packshot.Surface);
        Assert.Equal(SurfaceMode.Grounded, soft.Surface);
    }

    [Fact]
    public void Catalog_OnlyPackshotIsSeamless_AndOnlySurpriseMeDefersToTheConcept()
    {
        var all = CreativeDirectionSeeder.Catalog();

        // Every scene-bearing direction grounds the piece. Seamless is the exception, not a soft default: it
        // strips the contact shadow AND the reflections, which is right for a cutout and wrong for everything
        // else. ConceptLed is narrower still — reserved for the direction whose promise IS the unexpected take.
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

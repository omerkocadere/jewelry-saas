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
        Assert.Contains("no surface", packshot.Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("float", packshot.Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("contact shadow", soft.Sentence, StringComparison.OrdinalIgnoreCase);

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

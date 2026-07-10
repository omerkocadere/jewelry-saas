using System.Text;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Services.AiStudio;

// Offline prompt dump (scene catalog v2, design spec §6): every tile × jewelry type × 4 Explore variations,
// TWO job ids per combination so the job-seeded divergence is visible side by side. No network, no DB, no
// cost — the catalog comes straight from the seeder's code-authored defaults.
var outPath = args.Length > 0 ? args[0] : "prompt-dump.md";
var composer = new TemplateSceneComposer();
JewelryType[] types =
[
    JewelryType.Ring,
    JewelryType.Necklace,
    JewelryType.Earring,
    JewelryType.Bracelet,
    JewelryType.Set,
    JewelryType.Unknown,
];
int[] jobIds = [4242, 4243];

var md = new StringBuilder("# Prompt Dump — Scene Catalog v2\n");
var variationCount = 0;

foreach (var scene in SceneFamilySeeder.BuildDefaultCatalog())
{
    md.AppendLine(
        $"\n## {scene.Key} — channels: {string.Join(", ", scene.RecommendedChannels)} · "
            + $"lights: {string.Join(", ", scene.CompatibleLightModes)}"
    );
    var channel = scene.RecommendedChannels.Count > 0 ? scene.RecommendedChannels[0] : AiStudioChannel.Square;

    foreach (var type in types)
    foreach (var jobId in jobIds)
    {
        md.AppendLine($"\n### {scene.Key} · {type} · channel={channel} · job={jobId}");
        var brief = new SceneBrief(
            jobId,
            new SceneFamilyBrief(
                scene.Key,
                scene.SceneSentence,
                scene.PropPool,
                scene.PalettePool,
                scene.Avoid,
                scene.CompatibleLightModes,
                scene.PlacementPool
            ),
            channel,
            VariationCount: 4,
            type,
            PinnedRole: null,
            VariationMode.Explore,
            UserDirection: null
        );

        foreach (var v in composer.Compose(brief))
        {
            var r = RenderRecipe.FromJson(v.RecipeJson)!;
            var light = r.Lighting[..Math.Min(60, r.Lighting.Length)];
            md.AppendLine(
                $"- **{v.Role}** · props: _{r.Props}_ · palette: _{r.Palette}_ · "
                    + $"placement: _{r.Placement}_ · light: _{light}…_"
            );
            md.AppendLine($"  > {v.Prompt}");
            variationCount++;
        }
    }
}

File.WriteAllText(outPath, md.ToString());
Console.WriteLine($"Wrote {outPath} ({variationCount} variations)");

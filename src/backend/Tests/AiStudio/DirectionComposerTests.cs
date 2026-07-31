using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;
using KuyumSmart.Infrastructure.Services.AiStudio;

namespace KuyumSmart.Tests.AiStudio;

public class DirectionComposerTests
{
    private static readonly CreativeScenePlan[] DefaultPlans =
    [
        new(
            "clean presentation",
            "a simple believable surface",
            "close and product-dominant",
            "soft even light",
            "neutral premium tones",
            "no competing props"
        ),
        new(
            "styled arrangement",
            "a complementary surface",
            "wider with generous negative space",
            "soft directional light",
            "harmonious tones",
            "one restrained supporting prop"
        ),
        new(
            "atmospheric mood",
            "a reflective surface",
            "asymmetric and cinematic",
            "controlled points of light",
            "rich balanced tones",
            "minimal atmospheric props"
        ),
        new(
            "graphic statement",
            "a bold seamless surface",
            "central and graphic",
            "clean directional highlights",
            "confident tonal contrast",
            "no props"
        ),
    ];

    /// <summary>The archived plan the reproduce/edit tests pin — a look deliberately unlike <see cref="DefaultPlans"/>
    /// so "the recipe won, not a fresh sample" is unambiguous in an assertion.</summary>
    private static readonly CreativeScenePlan PinnedPlan =
        new("archived", "marble", "centred", "hard light", "monochrome", "no props");

    private static CreativeBrief Brief(
        int count,
        string? user = null,
        RenderRecipe? reproduce = null,
        CreativeScenePlan[]? plans = null,
        MetalColour metalColour = MetalColour.Unknown,
        SurfaceMode surface = SurfaceMode.Grounded
    ) =>
        new(
            JobId: 42,
            Direction: new DirectionBrief(
                "dark-luxury",
                "a dark, luxurious jewelry world",
                "cheap plastic look",
                surface
            ),
            Channel: AiStudioChannel.Ecommerce,
            VariationCount: count,
            JewelryType: JewelryType.Ring,
            MetalColour: metalColour,
            UserDirection: user,
            Plans: plans ?? DefaultPlans,
            Reproduce: reproduce
        );

    /// <summary>Single-plan brief helper for the metal-colour lock tests — only <see cref="JewelryType"/> and
    /// <see cref="MetalColour"/> vary, one variation is enough to inspect the composed system prompt.</summary>
    private static CreativeBrief Brief(JewelryType type, MetalColour metalColour) =>
        Brief(1, metalColour: metalColour) with
        {
            JewelryType = type,
        };

    private readonly DirectionComposer _composer = new();

    [Fact]
    public void Compose_EveryPrompt_CarriesItsPlanFields_AngleWording_AndIdentityInSystemPrompt()
    {
        var plans = new[]
        {
            new CreativeScenePlan(
                "gifting",
                "velvet case",
                "close product-dominant",
                "warm glow",
                "green and gold",
                "one prop"
            ),
            new CreativeScenePlan(
                "celebration",
                "polished stone",
                "asymmetric negative space",
                "soft festive light",
                "cool tones",
                "minimal props"
            ),
        };
        var set = _composer.Compose(Brief(2, plans: plans));
        Assert.Equal(2, set.Count);
        Assert.Contains("velvet case", set[0].Prompt);
        Assert.Contains("polished stone", set[1].Prompt);
        // Angle wording present in the main prompt (anchor, not prison):
        Assert.Contains("source view as a geometric anchor", set[0].Prompt);
        // Identity lock lives in the SEPARATE system_prompt channel, not the main prompt:
        Assert.Contains("Keep the jewelry's design unchanged", set[0].SystemPrompt);
        Assert.DoesNotContain("Keep the jewelry's design unchanged", set[0].Prompt);
        // No retired intent language:
        Assert.DoesNotContain("editorial interpretation", set[0].Prompt);
    }

    [Fact]
    public void Compose_ClampsVariationCount_ToAvailablePlans()
    {
        // brief.Plans.Count caps the set, the way IntentOrder.Length used to.
        var set = _composer.Compose(Brief(10));
        Assert.Equal(DefaultPlans.Length, set.Count);
    }

    [Fact]
    public void Compose_EveryPrompt_BansPeople_InSystemPromptNotMainPrompt_NoForcedCameraAxis()
    {
        foreach (var v in _composer.Compose(Brief(4)))
        {
            Assert.Contains("Do not add", v.SystemPrompt);
            Assert.DoesNotContain("Do not add", v.Prompt);
            Assert.DoesNotContain("three-quarter angle", v.Prompt);
        }
    }

    [Fact]
    public void Compose_EveryPrompt_UsesAngleAsAnchorNotPrison_AndIntegratesLightingIntoScene()
    {
        foreach (var v in _composer.Compose(Brief(4)))
        {
            // Angle is a code-owned anchor clause (AngleFreedom), never a hard lock...
            Assert.Contains("geometric anchor", v.Prompt);
            // ...but lighting/reflections/contact shadow adapt to the new scene, so the piece
            // isn't frozen/pasted-on.
            Assert.Contains("Integrate the piece into the scene", v.Prompt);
            Assert.Contains("contact shadow", v.Prompt);
            // The design lock must NOT freeze environmental reflections or the pixels themselves.
            Assert.DoesNotContain("texture and reflections", v.Prompt);
            Assert.DoesNotContain("appearance exactly as captured", v.Prompt);
            Assert.DoesNotContain("do not alter or repose", v.Prompt);
        }
    }

    [Fact]
    public void Compose_FourVariations_MixesAngleFreedomAcrossTheSet()
    {
        // AngleBudget.Distribute must actually vary the set — never a uniform, monotonous angle across variations.
        var prompts = _composer.Compose(Brief(4)).Select(v => v.Prompt).ToList();
        Assert.Contains(prompts, p => p.Contains("you may make a subtle"));
        Assert.Contains(prompts, p => p.Contains("keep the piece's original viewing perspective"));
    }

    [Fact]
    public void Compose_EveryVariation_CarriesItsBudgetAngle_OnTheRenderVariation_ForPersistence()
    {
        // The angle is denormalized onto AiStudioAsset from RenderVariation.Angle. Each variation must carry the
        // AngleBudget slot for its index (anchor-first alternation), so the stored provenance matches the angle
        // the prompt actually rendered under — not a re-parse of the recipe.
        var set = _composer.Compose(Brief(4));
        Assert.Equal(
            [AngleFreedom.SourceClose, AngleFreedom.Subtle, AngleFreedom.SourceClose, AngleFreedom.Subtle],
            set.Select(v => v.Angle)
        );
    }

    [Fact]
    public void Compose_EveryPrompt_CarriesProfessionalLightingAndRestrainedStyling()
    {
        // Spec §5's prompt formula: light is NOT fully free — "professional jewelry lighting that preserves
        // the true metal colour" is the identity-favouring constraint on it, and "restrained styling" keeps
        // the props from taking over. Both are quality anchors that must survive the plan-driven rewrite.
        foreach (var v in _composer.Compose(Brief(4)))
        {
            Assert.Contains("professional jewelry lighting", v.Prompt);
            Assert.Contains("restrained styling", v.Prompt);
            Assert.Contains("true metal colour", v.Prompt);
        }
    }

    [Fact]
    public void Compose_EveryPrompt_ReframesForComposition_WithMargin_NotSourceCrop()
    {
        // Bug: the edit model inherited the source photo's crop/scale, so a tight close-up source produced a
        // piece that filled the frame edge-to-edge. The prompt must order an explicit reframe with a margin
        // floor, independent of how the jeweler framed the source.
        foreach (var v in _composer.Compose(Brief(4)))
        {
            Assert.Contains("do not keep the source photo's crop", v.Prompt);
            Assert.Contains("margin", v.Prompt);
        }
    }

    [Theory]
    [InlineData(SurfaceMode.Grounded, "rests in natural contact with it")]
    [InlineData(SurfaceMode.Seamless, "clean cutout on the seamless background")]
    [InlineData(SurfaceMode.ConceptLed, "deliberately suspended when that is the idea")]
    public void Compose_GroundingClause_FollowsTheDirectionsSurfaceMode(SurfaceMode surface, string expected)
    {
        foreach (var v in _composer.Compose(Brief(4, surface: surface)))
            Assert.Contains(expected, v.Prompt);
    }

    [Fact]
    public void Compose_SeamlessDirection_NeverOrdersAContactShadowOrReflection()
    {
        // The bug this fixes: a hardcoded "rests on the surface with a soft contact shadow" was appended to EVERY
        // prompt, so white-packshot's own prompt ordered a contact shadow while its Avoid list forbade one — a
        // self-contradicting prompt. The clause is now chosen by SurfaceMode, so the two can never disagree.
        foreach (var v in _composer.Compose(Brief(4, surface: SurfaceMode.Seamless)))
        {
            Assert.DoesNotContain("contact shadow where they meet", v.Prompt);
            Assert.Contains("no contact shadow and no environmental reflections", v.Prompt);
        }
    }

    [Fact]
    public void Compose_Grounded_IsTheDefault_AndDoesNotLeakTheConceptLedEscapeHatch()
    {
        // Grounding must NOT hinge on the planner's free-text concept: the deterministic fallback plans all name
        // a surface and none mentions floating, so a concept-keyed escape hatch silently never fires there.
        var solo = _composer.Compose(Brief(1))[0].Prompt;
        Assert.Contains("Ground the piece believably on the described surface", solo);
        Assert.DoesNotContain("deliberately suspended", solo);
    }

    [Fact]
    public void Compose_EveryPrompt_HonoursDirectionAvoidClause_InMainPromptOnly()
    {
        foreach (var v in _composer.Compose(Brief(4)))
        {
            Assert.Contains("Avoid cheap plastic look", v.Prompt);
            Assert.DoesNotContain("Avoid", v.SystemPrompt);
        }
    }

    [Fact]
    public void SystemPrompt_IncludesPositiveMetalLock_ForKnownColour()
    {
        var brief = Brief(JewelryType.Ring, MetalColour.YellowGold); // helper builds a 1-plan brief
        var v = _composer.Compose(brief)[0];
        Assert.Contains("yellow gold", v.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not shift it toward rose, copper", v.SystemPrompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SystemPrompt_OmitsMetalLock_ForUnknownColour_ButKeepsIdentityAndGuard()
    {
        var brief = Brief(JewelryType.Ring, MetalColour.Unknown);
        var v = _composer.Compose(brief)[0];
        Assert.DoesNotContain("yellow-gold hue", v.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Keep the jewelry's design unchanged", v.SystemPrompt); // IdentityLock present
        Assert.Contains("do not redraw the piece's geometry", v.SystemPrompt); // EndGuard present
        Assert.DoesNotContain("  ", v.SystemPrompt); // no double space from empty lock
    }

    [Fact]
    public void ComposeEdit_LocksIdentityInSystemPrompt_ButNeverRestagesTheScene()
    {
        var edit = _composer.ComposeEdit(
            new EditBrief(
                JobId: 7,
                Instruction: "make the backdrop darker",
                JewelryType: JewelryType.Ring,
                RecipeJson: "{}",
                Angle: AngleFreedom.SourceClose
            )
        );

        // The metal-colour guard rides in via the identity lock — now on the SEPARATE system_prompt channel.
        Assert.Contains("exact metal colour", edit.SystemPrompt);
        Assert.DoesNotContain("exact metal colour", edit.Prompt);
        Assert.Contains("keep the existing scene, lighting and composition exactly", edit.Prompt);
        // An edit applies ONE change; the render path's staging/lighting directives would CONTRADICT the
        // "keep the existing scene" clause above — that contradiction class is what Motor v2 exists to kill.
        Assert.DoesNotContain("restrained styling", edit.Prompt);
        Assert.DoesNotContain("professional jewelry lighting", edit.Prompt);
        Assert.DoesNotContain("Integrate the piece into the scene", edit.Prompt);
        // Recipe passes through unchanged — the edit path doesn't touch it.
        Assert.Equal("{}", edit.RecipeJson);
    }

    [Fact]
    public void ComposeEdit_CarriesTheSourceAngle_OntoTheRenderVariation()
    {
        // An edit inherits the source variation's angle (the caller reads it from the source asset's own column)
        // onto the persisted RenderVariation.Angle, so a "Düzenle" hop keeps provenance truthful instead of
        // resetting to the anchor.
        var edit = _composer.ComposeEdit(
            new EditBrief(
                JobId: 7,
                Instruction: "make the backdrop darker",
                JewelryType: JewelryType.Ring,
                RecipeJson: new RenderRecipe("dark-luxury", PinnedPlan, AngleFreedom.Subtle, null).ToJson(),
                Angle: AngleFreedom.Subtle
            )
        );
        Assert.Equal(AngleFreedom.Subtle, edit.Angle);
    }

    [Fact]
    public void Compose_FoldsUserDirection_IntoEveryPrompt()
    {
        foreach (var v in _composer.Compose(Brief(2, user: "snowy backdrop")))
            Assert.Contains("snowy backdrop", v.Prompt);
    }

    [Fact]
    public void Compose_Reproduce_PinsPlanAndAngle_ForEveryVariation()
    {
        var pinned = new RenderRecipe("dark-luxury", PinnedPlan, AngleFreedom.Subtle, "gold ribbon");
        foreach (var v in _composer.Compose(Brief(3, user: "add a soft ribbon accent", reproduce: pinned)))
        {
            var r = RenderRecipe.FromJson(v.RecipeJson)!;
            Assert.Equal(PinnedPlan, r.Plan);
            Assert.Equal(AngleFreedom.Subtle, r.Angle);
            // Pinned onto the persisted field too, not only the recipe JSON — that is what reaches AiStudioAsset.
            Assert.Equal(AngleFreedom.Subtle, v.Angle);
            Assert.Contains("marble", v.Prompt);
            // The CURRENT job supplied its own user direction, so it wins over the reproduced recipe's —
            // see Compose_Reproduce_CarriesSourceUserDirection_WhenNewJobSuppliesNone for the fallback case.
            Assert.Equal("add a soft ribbon accent", r.UserDirection);
            Assert.Contains("add a soft ribbon accent", v.Prompt);
        }
    }

    [Fact]
    public void Compose_Reproduce_CarriesSourceUserDirection_WhenNewJobSuppliesNone()
    {
        // "Generate in this style" must carry forward the source render's free-text instruction when the new
        // job itself supplies none — losing this silently would strand jewelers' saved instructions.
        var pinned = new RenderRecipe("dark-luxury", PinnedPlan, AngleFreedom.Subtle, "no shadows");
        foreach (var v in _composer.Compose(Brief(2, user: null, reproduce: pinned)))
        {
            var r = RenderRecipe.FromJson(v.RecipeJson)!;
            Assert.Equal("no shadows", r.UserDirection);
            Assert.Contains("no shadows", v.Prompt);
        }
    }

    [Fact]
    public void Compose_Reproduce_WithNoStoredPlan_DrawsFreshAngle_NotDefaultSourceClose()
    {
        // A legacy recipe (recorded before Plan/Angle existed) round-trips with Plan = null. Plan degrades
        // cleanly to a fresh one via `??`, but AngleFreedom is a non-nullable enum — pinning `Reproduce.Angle`
        // unconditionally would silently pin default(AngleFreedom) = SourceClose instead of drawing from the
        // budget. Assert the angle pin is gated on the SAME condition as the plan fallback.
        var legacyRecipe = RenderRecipe.FromJson("{\"DirectionKey\":\"dark-luxury\",\"Intent\":0,\"UserDirection\":null}");
        Assert.NotNull(legacyRecipe);
        Assert.Null(legacyRecipe!.Plan);

        var prompts = _composer.Compose(Brief(4, reproduce: legacyRecipe)).Select(v => v.Prompt).ToList();
        // A fresh 4-set draws from AngleBudget.Distribute — must still mix Subtle/SourceClose, not pin every
        // variation to the enum default (SourceClose) the way an ungated `Reproduce.Angle` would.
        Assert.Contains(prompts, p => p.Contains("you may make a subtle"));
    }
}

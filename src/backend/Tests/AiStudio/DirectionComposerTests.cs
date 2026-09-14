using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;
using KuyumSmart.Infrastructure.Services.AiStudio;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// What a unit test can and cannot say about a prompt.
///
/// It CAN check that the composer wired the right things together: that the planner's values reach the model,
/// that a code-owned enum actually selects a different clause, that the identity lock rides the system channel
/// and not the creative one, that reproduce pins what it promises.
///
/// It CANNOT check that the wording is any good — that only a rendered image answers. So these tests never
/// assert on prose because we like how it reads. <c>Assert.Contains("fully styled campaign shot")</c> only asks
/// whether a constant we wrote is inside a string we built from it: always true, no information, and it
/// quietly defends whatever phrasing happens to be there. Three such assertions guarded actively harmful
/// wording for a whole day while the suite stayed green.
///
/// The line: assert DOMAIN facts — a plan field, the jeweler's own text, an enum, a rendering order such as a
/// contact shadow, the piece's real-world size or the removal of the capture staging, and the absence of wording
/// we measured against real renders and found harmful.
/// </summary>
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

    /// <summary>The archived plan the reproduce/edit tests pin — deliberately unlike <see cref="DefaultPlans"/>
    /// so "the recipe won, not a fresh sample" is unambiguous in an assertion.</summary>
    private static readonly CreativeScenePlan PinnedPlan = new(
        "archived",
        "marble",
        "centred",
        "hard light",
        "monochrome",
        "no props"
    );

    /// <summary>That plan as a whole recipe, for tests that only need "this is a reproduce" and have no opinion
    /// about the user direction.</summary>
    private static readonly RenderRecipe Pinned = new("dark-luxury", PinnedPlan, null);

    /// <summary>Wording measured against real renders and found harmful. A regression guard, nothing more: it
    /// says only that we never return to phrasing we proved bad, never that the current phrasing is good.
    /// <list type="bullet">
    ///   <item><c>restrained styling</c> — read as "strip the scene bare"; the planner's props stopped rendering.</item>
    ///   <item><c>of the frame's long edge</c> — subject size as a fraction; three rounds came back at ~50% regardless.</item>
    ///   <item><c>Avoid </c> — a bare negative noun-list. The model has no negative vector, so it reads the nouns.</item>
    ///   <item><c>softbox</c> — a code constant naming the KEY LIGHT beside the plan's own <c>lighting</c> axis; it
    ///     overruled an axis the planner must diverge on, so every render got the same flat key.</item>
    ///   <item><c>restage</c> — an order to re-render the subject: the halo ring came back as a stock catalogue ring
    ///     with idealised stones (assets 477/478).</item>
    ///   <item><c>compose the frame fresh</c> — a second owner for the camera, placed last: it overrode the
    ///     "keep the viewpoint" sentence and the ring turned to a front view (asset 477).</item>
    ///   <item><c>planned props belong in frame</c> — ordered props into every scene, beside plans that said
    ///     "no props".</item>
    ///   <item><c>no environmental reflections</c> — with no contact shadow as well, a piece on white read as a 3D
    ///     render (assets 477/478).</item>
    /// </list></summary>
    private static readonly string[] MeasuredHarmful =
    [
        "restrained styling",
        "of the frame's long edge",
        "Avoid ",
        "softbox",
        "restage",
        "compose the frame fresh",
        "planned props belong in frame",
        "no environmental reflections",
    ];

    private static CreativeBrief Brief(
        int count,
        string? user = null,
        RenderRecipe? reproduce = null,
        CreativeScenePlan[]? plans = null,
        MetalColour metalColour = MetalColour.Unknown,
        SurfaceMode surface = SurfaceMode.Grounded,
        SubjectScale scale = SubjectScale.Balanced
    ) =>
        new(
            JobId: 42,
            // Through the shared factory, not a second inline DirectionBrief, so a new direction axis lands in one
            // place and these tests can never silently exercise its default.
            Direction: AiStudioTestData.Direction(surface, scale),
            Channel: AiStudioChannel.Square,
            VariationCount: count,
            JewelryType: JewelryType.Ring,
            MetalColour: metalColour,
            UserDirection: user,
            Plans: plans ?? DefaultPlans,
            Reproduce: reproduce
        );

    private static CreativeBrief Brief(JewelryType type, MetalColour metalColour) =>
        Brief(1, metalColour: metalColour) with
        {
            JewelryType = type,
        };

    private readonly DirectionComposer _composer = new();

    // ── What the planner decides must reach the model ────────────────────────────────────────────────────

    [Fact]
    public void Compose_CarriesEveryPlanAxis_AndTheDirectionsWorld_AsProseNotLabels()
    {
        var prompt = _composer.Compose(Brief(1))[0].Prompt;
        var plan = DefaultPlans[0];

        foreach (
            var axis in new[]
            {
                plan.Concept,
                plan.Surface,
                plan.Composition,
                plan.Lighting,
                plan.ColorRelation,
                plan.PropApproach,
            }
        )
            Assert.Contains(axis, prompt);

        Assert.Contains(AiStudioTestData.Direction().Sentence, prompt);

        // Google's guide opens on this: "a simple list of keywords won't cut it; you need to describe the scene
        // narratively." This guards the grammar the values arrive in, not the sentence around them.
        foreach (var label in new[] { "Scene:", "Composition:", "Lighting:", "Colour:", "Props:" })
            Assert.DoesNotContain(label, prompt);
    }

    [Fact]
    public void Compose_ClampsVariationCount_ToAvailablePlans()
    {
        Assert.Equal(DefaultPlans.Length, _composer.Compose(Brief(10)).Count);
    }

    [Fact]
    public void Compose_FoldsTheJewelersOwnDirection_IntoEveryPrompt()
    {
        foreach (var v in _composer.Compose(Brief(2, user: "snowy backdrop")))
            Assert.Contains("snowy backdrop", v.Prompt);
    }

    [Fact]
    public void Compose_VariationsDifferOnlyByTheirPlans_CodeAddsNoPerVariationVariable()
    {
        // The viewpoint used to alternate across a set (every second variation was allowed to re-angle), so two
        // variations of one plan could still disagree about the camera. Everything code-owned is now a per-SET
        // fact: given four identical plans, the four prompts must be identical.
        var samePlan = Enumerable.Repeat(DefaultPlans[0], 4).ToArray();

        Assert.Single(_composer.Compose(Brief(4, plans: samePlan)).Select(v => v.Prompt).Distinct());
        Assert.Equal(4, _composer.Compose(Brief(4)).Select(v => v.Prompt).Distinct().Count());
    }

    // ── Code-owned orders ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Compose_BothOpeners_DescribeThePiece_AndRemoveWhatItWasPhotographedWith()
    {
        // The jeweler's photo shows the piece in a stand, on a bust or in a hand, and both models carried that
        // staging into the render — a beige floor under a white packshot, the stand remade as a cushion in a
        // marble scene. The removal order must reach the model whether or not a set reference rides along, and
        // the detected type and colour must describe what is being kept.
        var single = _composer.Compose(Brief(JewelryType.Ring, MetalColour.YellowGold))[0].Prompt;
        var reference = _composer.Compose(
            Brief(1, reproduce: Pinned, metalColour: MetalColour.YellowGold) with
            {
                HasSceneReference = true,
            }
        )[0].Prompt;

        foreach (var prompt in new[] { single, reference })
        {
            Assert.Contains("yellow-gold ring", prompt);
            Assert.Contains("displayed on or held by", prompt);
        }
    }

    [Fact]
    public void Compose_SurfaceMode_SelectsADistinctClausePerMode()
    {
        // Grounding is the direction's call, never the planner's free text. All this can prove is that the three
        // modes really do branch — that no two collapse onto the same order.
        SurfaceMode[] modes = [SurfaceMode.Grounded, SurfaceMode.Seamless, SurfaceMode.ConceptLed];
        var prompts = modes.Select(mode => _composer.Compose(Brief(1, surface: mode))[0].Prompt);

        Assert.Equal(modes.Length, prompts.Distinct().Count());
    }

    [Fact]
    public void Compose_OnlyGroundedPlacement_OrdersContactWithASceneSurface()
    {
        // A grounded scene puts the piece in contact with what it rests on; a seamless packshot has no scene
        // surface to meet, only the white background and a faint shadow beneath the piece.
        Assert.Contains("contact shadow where they meet", _composer.Compose(Brief(1))[0].Prompt);
        Assert.DoesNotContain(
            "contact shadow where they meet",
            _composer.Compose(Brief(1, surface: SurfaceMode.Seamless))[0].Prompt
        );
    }

    [Fact]
    public void Compose_EveryPlacementMode_OrdersThePiecesRealWorldSize()
    {
        // Scale is the most frequent jewelry-render failure, and a ring sized to the prop beside it reads as a
        // toy. No mode may drop the order.
        foreach (var mode in new[] { SurfaceMode.Grounded, SurfaceMode.Seamless, SurfaceMode.ConceptLed })
            Assert.Contains("true real-world size", _composer.Compose(Brief(1, surface: mode))[0].Prompt);
    }

    [Fact]
    public void Compose_FillDirection_LeavesTheWholeFramingToTheShotType()
    {
        // A listing shot's framing is the standard itself, so the plan's composition must not reach the prompt
        // beside it — packshot plans kept naming margins ("off-center with generous white space") even after the
        // planner was told size is not theirs. Every other scale still carries the plan's composition.
        var plan = DefaultPlans[0];

        Assert.DoesNotContain(plan.Composition, _composer.Compose(Brief(1, scale: SubjectScale.Fill))[0].Prompt);
        Assert.Contains(plan.Composition, _composer.Compose(Brief(1, scale: SubjectScale.Balanced))[0].Prompt);
        Assert.Contains(plan.Composition, _composer.Compose(Brief(1, scale: SubjectScale.Airy))[0].Prompt);
    }

    [Fact]
    public void Compose_SubjectScale_SelectsADistinctShotTypePerScale()
    {
        // A marketplace packshot (Amazon wants >=85% frame fill) and an editorial spread need opposite framing,
        // so one shared order could only ever be right for one of them.
        SubjectScale[] scales = [SubjectScale.Balanced, SubjectScale.Fill, SubjectScale.Airy];
        var prompts = scales.Select(scale => _composer.Compose(Brief(1, scale: scale))[0].Prompt);

        Assert.Equal(scales.Length, prompts.Distinct().Count());
    }

    // ── The two channels must stay separate ──────────────────────────────────────────────────────────────

    [Fact]
    public void Compose_KeepsIdentityAndProtectionOnTheSystemChannel_OutOfTheCreativePrompt()
    {
        foreach (var v in _composer.Compose(Brief(4)))
        {
            Assert.Contains("Keep the jewelry's design unchanged", v.SystemPrompt);
            Assert.Contains("do not redraw the piece's geometry", v.SystemPrompt);
            Assert.DoesNotContain("Keep the jewelry's design unchanged", v.Prompt);
            Assert.DoesNotContain("Do not add", v.Prompt);
        }
    }

    [Fact]
    public void SystemPrompt_LocksAKnownMetalColour_AndOmitsTheLockCleanlyWhenUnknown()
    {
        var known = _composer.Compose(Brief(JewelryType.Ring, MetalColour.YellowGold))[0].SystemPrompt;
        Assert.Contains("yellow gold", known, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("do not shift it toward rose, copper", known, StringComparison.OrdinalIgnoreCase);

        var unknown = _composer.Compose(Brief(JewelryType.Ring, MetalColour.Unknown))[0].SystemPrompt;
        Assert.DoesNotContain("yellow-gold hue", unknown, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Keep the jewelry's design unchanged", unknown); // identity survives the omission
        Assert.DoesNotContain("  ", unknown); // and the empty lock leaves no double space behind
    }

    // ── Wording we measured and rejected ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Compose_NeverReturnsToWordingMeasuredHarmful()
    {
        var prompts = new[] { SurfaceMode.Grounded, SurfaceMode.Seamless, SurfaceMode.ConceptLed }
            .SelectMany(mode => _composer.Compose(Brief(4, surface: mode)))
            .Concat(_composer.Compose(Brief(4, reproduce: Pinned) with { HasSceneReference = true }))
            .Select(v => v.Prompt);

        foreach (var prompt in prompts)
        {
            foreach (var phrase in MeasuredHarmful)
            {
                Assert.DoesNotContain(phrase, prompt, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Compose_SendsTheDirectionsAvoidListOnNoChannel_TheImageModelHasNoNegativeVector()
    {
        // Google is explicit: "describe what you want, not what you don't want." A trailing "Avoid ribbons,
        // bows, gift wrap" puts those nouns INTO the scene. The list still binds one layer earlier — the planner
        // receives it in its user instruction and plans a scene that never contains the forbidden things.
        var avoid = AiStudioTestData.Direction().Avoid;
        foreach (var v in _composer.Compose(Brief(4)))
        {
            Assert.DoesNotContain(avoid, v.Prompt);
            Assert.DoesNotContain(avoid, v.SystemPrompt);
        }
    }

    // ── Reproduce pins what it promises ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Compose_Reproduce_PinsThePlan_AndLetsTheNewJobsOwnDirectionWin()
    {
        var pinned = new RenderRecipe("dark-luxury", PinnedPlan, "gold ribbon");

        foreach (var v in _composer.Compose(Brief(3, user: "add a soft ribbon accent", reproduce: pinned)))
        {
            var recipe = RenderRecipe.FromJson(v.RecipeJson)!;
            Assert.Equal(PinnedPlan, recipe.Plan);
            Assert.Contains("marble", v.Prompt);
            Assert.Equal("add a soft ribbon accent", recipe.UserDirection);
        }
    }

    [Fact]
    public void Compose_Reproduce_CarriesTheSourceUserDirection_WhenTheNewJobSuppliesNone()
    {
        // "Generate in this style" must carry forward the source render's free-text instruction — losing it
        // silently would strand jewelers' saved instructions.
        var pinned = new RenderRecipe("dark-luxury", PinnedPlan, "no shadows");

        foreach (var v in _composer.Compose(Brief(2, user: null, reproduce: pinned)))
        {
            Assert.Equal("no shadows", RenderRecipe.FromJson(v.RecipeJson)!.UserDirection);
            Assert.Contains("no shadows", v.Prompt);
        }
    }

    [Fact]
    public void Compose_Reproduce_WithNoStoredPlan_UsesTheFreshPlans()
    {
        // A legacy recipe recorded before plans existed round-trips with Plan = null; it must degrade to the
        // planner's fresh plans rather than to an empty scene.
        var legacy = RenderRecipe.FromJson("""{"DirectionKey":"dark-luxury","Intent":0,"UserDirection":null}""");
        Assert.NotNull(legacy);
        Assert.Null(legacy.Plan);

        var set = _composer.Compose(Brief(4, reproduce: legacy));

        for (var i = 0; i < set.Count; i++)
            Assert.Contains(DefaultPlans[i].Concept, set[i].Prompt);
    }

    // ── A set reference is a second image, and the prompt is the only thing that labels it ───────────────

    [Fact]
    public void Compose_WithSceneReference_NamesTheImages_AndDescribesThePiece_OnBothChannels()
    {
        // Gemini has no API field for an image's role, so the prompt text is the whole labelling mechanism.
        // Detected type + colour are what the description is made of, so this asserts they reach it. The system
        // channel must lead with the guard: kie has no system channel and folds this text in ahead of the prompt,
        // trimming from the tail.
        var brief = Brief(1, reproduce: Pinned, metalColour: MetalColour.TwoTone) with
        {
            JewelryType = JewelryType.Bracelet,
            HasSceneReference = true,
        };

        var v = _composer.Compose(brief)[0];

        Assert.Contains("first image", v.Prompt);
        Assert.Contains("second image", v.Prompt);
        Assert.Contains("two-tone bracelet", v.Prompt);
        Assert.StartsWith(JewelryIdentityRules.SceneReferenceGuard, v.SystemPrompt);
        // The metal-colour lock is the rule that broke when reproduce skipped vision — a two-tone piece came back
        // in three different metal colours across three renders.
        Assert.Contains(JewelryIdentityRules.MetalColourLock(MetalColour.TwoTone), v.SystemPrompt);
    }

    [Fact]
    public void Compose_WithoutSceneReference_NeverPointsAtASecondImage()
    {
        // A pinned recipe can carry no reference key — an older recipe, or a source that never had one — and the
        // runner then leaves the flag false. Prose pointing at an image the request does not carry is worse than
        // prose that never mentions one.
        foreach (var v in _composer.Compose(Brief(4, reproduce: Pinned)))
        {
            Assert.DoesNotContain("first image", v.Prompt);
            Assert.DoesNotContain("second image", v.Prompt);
            Assert.DoesNotContain(JewelryIdentityRules.SceneReferenceGuard, v.SystemPrompt);
        }
    }

    // ── An edit changes one thing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ComposeEdit_AppliesOneChange_KeepsIdentityOnTheSystemChannel_AndPassesTheRecipeThrough()
    {
        var edit = _composer.ComposeEdit(
            new EditBrief(
                JobId: 7,
                JewelryType: JewelryType.Ring,
                Instruction: "make the backdrop darker",
                RecipeJson: new RenderRecipe("dark-luxury", PinnedPlan, null).ToJson()
            )
        );

        Assert.Contains("make the backdrop darker", edit.Prompt);
        Assert.Contains("keep the existing scene, lighting and composition exactly", edit.Prompt);
        Assert.Contains("exact metal colour", edit.SystemPrompt);
        Assert.DoesNotContain("exact metal colour", edit.Prompt);

        // The render path builds a whole scene; an edit must not, or it would contradict the clause above.
        foreach (var axis in new[] { PinnedPlan.Concept, PinnedPlan.Surface, PinnedPlan.Lighting })
            Assert.DoesNotContain(axis, edit.Prompt);

        // The recipe passes through untouched — a "Düzenle" hop keeps provenance truthful.
        Assert.Equal(PinnedPlan, RenderRecipe.FromJson(edit.RecipeJson)!.Plan);
    }
}

using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// Everything the composer needs for an iterate-edit job ("Düzenle", playbook §5.7): one finished render +
/// ONE instruction → one edited variation. There is no scene to compose — the scene already exists in the
/// input image and must stay untouched; the prompt's job is the instructed change plus the identity lock.
/// </summary>
/// <param name="JobId">Seeds the edit's provider seed (<c>StableSeed("edit:" + jobId)</c>) so retries of the
/// same edit draw a fresh seed per job, matching the render path's job-based seeding.</param>
/// <param name="JewelryType">Inherited from the source asset's job — drives the type-specific identity lock.</param>
/// <param name="Instruction">The jeweler's single normalized instruction (whitespace-collapsed, non-blank).</param>
/// <param name="RecipeJson">The source asset's stored recipe, copied verbatim onto the edited variation: the
/// LOOK is unchanged by design, so "generate in this style" keeps working from the edited image too.</param>
/// <param name="Angle">The source asset's angle-freedom budget, read from its own denormalized column and carried
/// onto the edited variation — an edit keeps the source's look, so it keeps its provenance too.</param>
public sealed record EditBrief(
    int JobId,
    JewelryType JewelryType,
    string Instruction,
    string RecipeJson,
    AngleFreedom Angle
);

namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// What kind of work an <see cref="AiStudioJob"/> performs. One job table, one state machine, one credit/refund
/// path — the kind only branches the runner's pipeline (scene composition + background removal vs a single
/// instructed edit).
/// </summary>
public enum AiStudioJobKind
{
    /// <summary>The classic render: source photo → background removal → N scene variations.</summary>
    Render = 0,

    /// <summary>
    /// Iterate-edit ("Düzenle", playbook §5.7): one finished library asset + ONE free-text instruction →
    /// a single edited variation. No scene composition, no background removal — the input is already a
    /// finished render. Chained edits are deliberately one hop each (instruction never accumulates): if an
    /// edit drifts, the user restarts clean from a concrete image — Google's anti-drift pattern baked into UX.
    /// </summary>
    Edit = 1,

    /// <summary>
    /// Print/4K upscale: one finished library asset → the SAME image pixel-upscaled to a print-grade master
    /// (~4K long edge). Never a regeneration — a generative re-render at 4K could change the approved image;
    /// a pixel upscale preserves it exactly (the "beğenirse upscale" rule, playbook §6). No prompt, no scene,
    /// no background removal; flat <see cref="AiStudioChannels.UpscaleCreditCost"/> credit cost.
    /// </summary>
    Upscale = 2,
}

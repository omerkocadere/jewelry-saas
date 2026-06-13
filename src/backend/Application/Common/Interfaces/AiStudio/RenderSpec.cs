namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// The fully-resolved render instructions handed to an <see cref="IAiImageProvider"/>: the composed
/// positive prompt and a stable seed. Built by <see cref="KuyumSmart.Infrastructure.Services.AiStudio.PromptComposer"/> from the job's preset.
/// </summary>
/// <param name="Prompt">Fully composed prompt (base + scene + lighting + avoid-list folded in).</param>
/// <param name="Seed">Stable per-preset seed so renders are reproducible and preset-distinct.</param>
public sealed record RenderSpec(string Prompt, int Seed);

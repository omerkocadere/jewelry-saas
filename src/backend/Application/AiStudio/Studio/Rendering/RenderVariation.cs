using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>One fully-composed variation: the positive prompt, the separate <see cref="SystemPrompt"/> carrying
/// the identity/protection layer on its own higher-priority channel, its seed, and the structured recipe JSON.</summary>
public sealed record RenderVariation(string Prompt, string SystemPrompt, int Seed, string RecipeJson);

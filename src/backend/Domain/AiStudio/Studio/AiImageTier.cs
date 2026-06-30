namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Quality/cost tier of a render. The tier is never chosen directly by the user — it is implied by the
/// <see cref="AiStudioChannel"/> they pick (where the image will be used). It drives two things:
/// the model used (configured per tier, see <c>AiStudioOptions.FalAi.SocialModelId/PremiumModelId</c>)
/// and the credit cost per variation (premium uses a pricier model / 2K output, so it costs more credits).
/// </summary>
public enum AiImageTier
{
    /// <summary>Social-media volume: ≤1080 px, cheaper model, low credit cost. Instagram, WhatsApp, web.</summary>
    Social = 0,

    /// <summary>Premium/print: 2K output, highest-fidelity model, higher credit cost. E-commerce, magazine.</summary>
    Premium = 1,
}

using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Infrastructure.Services.Background;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

internal static class AiStudioServiceExtensions
{
    // AI Studio: credit wallet, expiry sweep, image provider (Stub or fal.ai), storage, scene composer,
    // and render job orchestration. Provider is config-selectable; Stub is the safe default.
    internal static IServiceCollection AddAiStudioInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddScoped<IAiStudioCreditService, CreditWalletService>();
        services.AddScoped<ICreditExpirySweeper, CreditExpirySweeper>();

        var providerKind = configuration.GetValue<AiImageProviderKind>($"{AiStudioOptions.SectionName}:Provider");
        if (providerKind == AiImageProviderKind.FalAi)
        {
            // Per-model request profiles: each fal edit model has its own request schema (Nano Banana's
            // resolution/seed/safety_tolerance vs MAI-Image's minimal aspect_ratio-only body), so a single
            // payload cannot serve them all. The resolver picks the right profile per configured model id.
            // Stateless → singletons; only wired on the FalAi path (the Stub provider needs none of this).
            services.AddSingleton<IFalEditModel, NanoBananaEditModel>();
            services.AddSingleton<IFalEditModel, MaiImageEditModel>();
            services.AddSingleton<FalEditModelResolver>();

            // Plain typed client — no resilience handler by design: a THROWN submit POST is ambiguous
            // (it may have entered the queue) and a blind auto-retry could create a second, billed render.
            // The provider owns its retries instead — one re-submit only on a definitive rejection, where
            // nothing was queued or billed (see FalAiImageProvider.SubmitAndAwaitAsync). The poll loop
            // handles its own transient errors within its configured timeout window. The API key is deliberately NOT a
            // default header: the provider attaches it per queue request only (see FalAiImageProvider),
            // because the same client also fetches presigned S3 URLs — which reject an extra Authorization
            // header — and the key must never leak to non-fal hosts. ApiKey presence is enforced by
            // AiStudioOptions.Validate (ValidateOnStart) — fails fast at app startup.
            services.AddHttpClient<IAiImageProvider, FalAiImageProvider>(client =>
                client.Timeout = TimeSpan.FromSeconds(120)
            );
        }
        else
        {
            services.AddHttpClient<IAiImageProvider, StubAiImageProvider>();
        }

        // Scene composer (the render "brain"): stateless + pure → singleton. TemplateSceneComposer is the
        // deterministic default; an LLM-backed composer can replace it behind ISceneComposer later.
        services.AddSingleton<ISceneComposer, TemplateSceneComposer>();

        services.AddScoped<IAiStudioAssetService, AiStudioAssetService>();
        services.AddScoped<IAiStudioJobQueue, AiStudioJobQueue>();
        services.AddScoped<IAiStudioJobRunner, AiStudioJobRunner>();

        return services;
    }
}

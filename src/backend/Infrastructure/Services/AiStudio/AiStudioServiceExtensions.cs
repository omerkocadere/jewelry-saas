using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers.FalAi;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers.KieAi;
using KuyumSmart.Infrastructure.Services.Background;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Named HTTP clients for the image providers. The IO client is deliberately separate from the vendor
/// ones and never carries credentials — see the registration comments.</summary>
internal static class AiStudioHttpClients
{
    /// <summary>Plain, UNAUTHENTICATED byte IO: presigned S3 sources and vendor result CDNs.</summary>
    internal const string Io = "aistudio-io";
}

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
        // Hangfire jobs are registered by their own type: Hangfire reads their filter attributes off that type.
        services.AddScoped<CreditExpirySweeper>();

        // Must always run on the server: it closes the one window Hangfire cannot. A job row and its queue entry
        // are two separate writes, so a process death between them leaves a job nothing would ever pick up
        // again — see AiStudioJobSweeper. Only a second process on the same database leaves it to the server
        // (BackgroundWork). Registered here rather than beside the other hosted service in DependencyInjection
        // because this one is AI Studio's, and AI Studio's wiring lives in this file.
        if (BackgroundWork.IsEnabled(configuration))
            services.AddHostedService<AiStudioJobSweeper>();

        // Per-model request profiles: each edit model has its own request schema (fal's Nano Banana takes
        // resolution/seed/safety_tolerance and a real system_prompt; kie's takes `image_input` instead of
        // `image_urls` and has no system channel), so a single payload cannot serve both. Stateless → singletons.
        // Registered for BOTH vendors unconditionally: ImageModelCatalog discriminates by Vendor, which is what
        // stops fal's "nano-banana" family matcher from claiming a kie id and building a fal-shaped body for it.
        //
        // ONLY the models actually reachable from config are wired. Nano Banana 2 is the edit model on both
        // vendors and covers both quality tiers through its own resolution bucket, so one profile per vendor is
        // the whole surface. FalMaiImageEditProfile and KieNanoBananaEditProfile stay in the tree as documented,
        // schema-verified fallbacks — see their own summaries — but are deliberately NOT registered: an
        // unregistered profile means ImageModelCatalog.Resolve returns null and the provider fails loudly on the
        // misconfiguration, which is the right answer for a model we do not intend to run.
        services.AddSingleton<IImageModelProfile, FalNanoBananaEditProfile>();
        services.AddSingleton<IImageModelProfile, KieNanoBanana2Profile>();
        services.AddSingleton<ImageModelCatalog>();

        // Plain typed clients — no resilience handler on any of these, by design: a THROWN submit POST is
        // ambiguous (it may have entered the vendor's queue) and a blind auto-retry could create a second,
        // billed render. The orchestrator owns its retries instead — one re-submit only on a definitive
        // rejection, where nothing was queued or billed (QueuedImageProvider.SubmitAndAwaitAsync); the poll loop
        // handles its own transient errors inside the configured timeout window.
        //
        // BOTH vendor clients are registered unconditionally, which is what makes AiStudio:Provider switchable
        // at RUNTIME. It used to branch the registration graph itself on a config value read at composition
        // time — that, and nothing else, is why flipping providers needed a restart.
        //
        // Each dialect attaches its own key per request rather than as a default header, because the key is
        // hot-reloadable from options while a default header is fixed when the client is built.
        // 30s, NOT the IO client's 120s: every call these two make is a small JSON exchange — a submit that
        // returns a queue ticket, a status read that returns one word. Neither transfers an image. The ceiling
        // has to stay well under AiStudio:Queue:PollTimeoutSeconds (300s), because that is the budget for the
        // WHOLE job and a single stalled poll spends this much of it before the loop can even retry: at 120s one
        // hung status read burned two thirds of the window and the job then died as a timeout. At 30s the loop
        // absorbs the stall and still has most of its window left.
        services.AddHttpClient<FalAiDialect>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<KieAiDialect>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<StubAiImageProvider>();

        // The IO client is separate and carries NO credentials, ever. It fetches presigned S3 sources (which
        // reject a request bearing an extra Authorization header alongside their query-string signature) and
        // vendor result CDNs. Splitting it from the vendor clients turns "never send the key to a non-vendor
        // host" from a rule someone has to remember into something the wiring guarantees.
        services.AddHttpClient(AiStudioHttpClients.Io, client => client.Timeout = TimeSpan.FromSeconds(120));

        // The active provider. AiStudio:Provider is read HERE and exactly once per scope: each render job runs in a
        // DI scope of its own (AiStudioRenderJob) and AiStudioJobRunner takes IAiImageProvider as a constructor
        // dependency, so the vendor is pinned for that job's whole lifetime — a config flip mid-job cannot split one
        // job across two vendors, or stamp one vendor's model id on the other's output.
        services.AddScoped<IAiImageProvider>(sp =>
        {
            var monitor = sp.GetRequiredService<IOptionsMonitor<AiStudioOptions>>();
            var settings = monitor.CurrentValue;

            if (settings.Provider == AiImageProviderKind.Stub)
                return sp.GetRequiredService<StubAiImageProvider>();

            IAiImageDialect dialect =
                settings.Provider == AiImageProviderKind.KieAi
                    ? sp.GetRequiredService<KieAiDialect>()
                    : sp.GetRequiredService<FalAiDialect>();

            // ValidateOnStart cannot catch a provider flipped at runtime onto a vendor with no key configured,
            // and the symptom downstream is a generic per-job rejection. One line here turns that into a
            // one-line diagnosis.
            var apiKey = settings.Provider == AiImageProviderKind.KieAi ? settings.KieAi.ApiKey : settings.FalAi.ApiKey;
            if (string.IsNullOrWhiteSpace(apiKey))
                sp.GetRequiredService<ILogger<AiStudioOptions>>()
                    .LogError(
                        "AiStudio:Provider is {Provider} but that vendor's own section has no ApiKey — every render will be rejected by the vendor.",
                        settings.Provider
                    );

            return new QueuedImageProvider(
                dialect,
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(AiStudioHttpClients.Io),
                sp.GetRequiredService<ImageModelCatalog>(),
                monitor,
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<QueuedImageProvider>>()
            );
        });

        // Scene composer (the render "brain"): stateless + pure → singleton. DirectionComposer is the
        // deterministic default; an LLM-backed composer can replace it behind ISceneComposer later.
        services.AddSingleton<ISceneComposer, DirectionComposer>();

        // CreativeSetPlanner: a vision LLM plans a diverse scene set per job. Provider is config-selectable
        // (AiStudio:Planner:Provider) for A/B comparing image quality across Anthropic and OpenAI — both typed
        // clients are registered unconditionally (each is cheap/idle until its provider is selected) and
        // IPlannerClient resolves to whichever the config picks. Both are wired even with no API key, so the
        // app still BOOTS without one — but with ThrowOnFailure defaulting to true a missing key now fails every
        // render rather than quietly downgrading it, which is the intended trade (see PlannerOptions).
        services.AddHttpClient<AnthropicPlannerClient>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<OpenAiPlannerClient>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IPlannerClient>(sp =>
        {
            var provider = sp.GetRequiredService<IOptionsMonitor<AiStudioOptions>>().CurrentValue.Planner.Provider;
            // Exhaustive on purpose — no `else` picking a vendor. AiStudio:Planner:Provider is [Required], so a
            // missing value already fails ValidateOnStart; this makes the same guarantee hold for a value the
            // enum gains later, instead of quietly routing it to whichever branch happened to be the fallback.
            return provider switch
            {
                PlannerProvider.OpenAi => sp.GetRequiredService<OpenAiPlannerClient>(),
                PlannerProvider.Anthropic => sp.GetRequiredService<AnthropicPlannerClient>(),
                _ => throw new InvalidOperationException(
                    $"AiStudio:Planner:Provider is '{provider?.ToString() ?? "(not set)"}', which has no client. "
                        + $"Set it to one of: {string.Join(", ", Enum.GetNames<PlannerProvider>())}."
                ),
            };
        });
        services.AddScoped<ICreativeSetPlanner, CreativeSetPlanner>();

        services.AddScoped<IAiStudioAssetService, AiStudioAssetService>();
        services.AddScoped<IAiStudioJobQueue, AiStudioJobQueue>();
        services.AddScoped<AiStudioRenderJob>();
        services.AddScoped<AiStudioJobRunner>();

        return services;
    }
}

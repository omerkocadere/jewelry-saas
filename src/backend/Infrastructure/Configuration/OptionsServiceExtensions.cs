using KuyumSmart.Application.Admin.ShortCodes;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Services.Label;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Configuration;

internal static class OptionsServiceExtensions
{
    internal static IServiceCollection AddInfrastructureOptions(this IServiceCollection services)
    {
        // Every options type follows the same contract: bind from its config section,
        // validate DataAnnotations, and fail fast at startup. Register them through one
        // helper so adding a new options type is a single line, not a copy-pasted block.
        services
            .AddValidatedOptions<SuperAdminOptions>(SuperAdminOptions.SectionName)
            .AddValidatedOptions<SubscriptionOptions>(SubscriptionOptions.SectionName)
            .AddValidatedOptions<ExchangeRateOptions>(ExchangeRateOptions.SectionName)
            .AddValidatedOptions<ShortCodeOptions>(ShortCodeOptions.SectionName)
            .AddValidatedOptions<AwsOptions>(AwsOptions.SectionName)
            .AddValidatedOptions<ImageOptions>(ImageOptions.SectionName)
            .AddValidatedOptions<LabelOptions>(LabelOptions.SectionName)
            .AddValidatedOptions<OpenTelemetryOptions>(OpenTelemetryOptions.SectionName)
            .AddValidatedOptions<AiStudioOptions>(AiStudioOptions.SectionName)
            .AddValidatedOptions<WelcomeCreditOptions>(WelcomeCreditOptions.SectionName)
            .AddValidatedOptions<AiStudioRenderOptions>(AiStudioRenderOptions.SectionName)
            .AddValidatedOptions<AiStudioInspirationOptions>(AiStudioInspirationOptions.SectionName)
            .AddValidatedOptions<TurnstileOptions>(TurnstileOptions.SectionName)
            .AddValidatedOptions<RegistrationOptions>(RegistrationOptions.SectionName)
            .AddValidatedOptions<FreezeListOptions>(FreezeListOptions.SectionName)
            .AddValidatedOptions<IdentificationOptions>(IdentificationOptions.SectionName)
            .AddValidatedOptions<DeviceAuthOptions>(DeviceAuthOptions.SectionName)
            .AddValidatedOptions<SecretProtectionOptions>(SecretProtectionOptions.SectionName)
            .AddValidatedOptions<IkasOptions>(IkasOptions.SectionName)
            .AddValidatedOptions<InvoicingOptions>(InvoicingOptions.SectionName)
            .AddValidatedOptions<ProxyHeadersOptions>(ProxyHeadersOptions.SectionName)
            .AddValidatedOptions<DhlExportOptions>(DhlExportOptions.SectionName);

        return services;
    }

    /// <summary>
    /// Binds <typeparamref name="TOptions"/> from the given configuration section,
    /// validates its DataAnnotations, and enforces validation at application startup.
    /// </summary>
    private static IServiceCollection AddValidatedOptions<TOptions>(
        this IServiceCollection services,
        string sectionName
    )
        where TOptions : class
    {
        services.AddOptions<TOptions>().BindConfiguration(sectionName).ValidateDataAnnotations().ValidateOnStart();

        return services;
    }
}

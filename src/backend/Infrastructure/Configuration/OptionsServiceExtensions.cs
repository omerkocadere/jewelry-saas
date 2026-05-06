using KuyumSmart.Application.Admin.ShortCodes;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Data.Seeders;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Services.Label;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Configuration;

internal static class OptionsServiceExtensions
{
    internal static IServiceCollection AddInfrastructureOptions(this IServiceCollection services)
    {
        services
            .AddOptions<SuperAdminOptions>()
            .BindConfiguration(SuperAdminOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<SubscriptionOptions>()
            .BindConfiguration(SubscriptionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ExchangeRateOptions>()
            .BindConfiguration(ExchangeRateOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ShortCodeOptions>()
            .BindConfiguration(ShortCodeOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<AwsOptions>()
            .BindConfiguration(AwsOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<ImageOptions>()
            .BindConfiguration(ImageOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<LabelOptions>()
            .BindConfiguration(LabelOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services
            .AddOptions<OpenTelemetryOptions>()
            .BindConfiguration(OpenTelemetryOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }
}

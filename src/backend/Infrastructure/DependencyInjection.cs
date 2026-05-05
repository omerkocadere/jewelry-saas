using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Localization;
using KuyumSmart.Infrastructure.Services.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment env
    )
    {
        services.AddCachingServices();
        services.AddDefaultAWSOptions(configuration.GetAWSOptions());
        services.AddInfrastructureServices();
        services.AddInfrastructureOptions();
        services.AddLocalizationServices();
        services.AddDatabase(configuration, env);
        services.AddAuthenticationServices();
        services.AddIdentityServices(env);

        return services;
    }
}

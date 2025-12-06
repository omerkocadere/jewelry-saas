using Microsoft.EntityFrameworkCore;
using RateAgent.Data;
using RateAgent.Services.Altinkaynak;
using RateAgent.Services.Harem;
using RateAgent.Workers;

namespace RateAgent.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRateAgentServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // Database
        services.AddDbContext<RateAgentDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("DefaultConnection"),
                sqlOptions =>
                {
                    sqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorNumbersToAdd: null
                    );
                }
            )
        );

        // Configuration options
        var haremOptions =
            configuration.GetSection(HaremOptions.SectionName).Get<HaremOptions>()
            ?? new HaremOptions();
        services.AddSingleton(haremOptions);

        var altinkaynakOptions =
            configuration.GetSection(AltinkaynakOptions.SectionName).Get<AltinkaynakOptions>()
            ?? new AltinkaynakOptions();
        services.AddSingleton(altinkaynakOptions);

        // Typed HttpClient for Altinkaynak
        services.AddHttpClient<AltinkaynakFetcher>(
            (serviceProvider, client) =>
            {
                var options = serviceProvider.GetRequiredService<AltinkaynakOptions>();
                client.BaseAddress = new Uri(options.Url);
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            }
        );

        // Fetcher services (singleton - maintains connection state)
        services.AddSingleton<HaremFetcher>();

        // Background workers
        services.AddHostedService<HaremWorker>();
        services.AddHostedService<AltinkaynakWorker>();

        return services;
    }
}

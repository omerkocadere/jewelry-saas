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
        // Validate connection string
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is required. Configure it in appsettings.json or user secrets."
            );
        }

        // Database
        services.AddDbContext<RateAgentDbContext>(options =>
            options.UseSqlServer(
                connectionString,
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
        var haremOptions = configuration.GetSection(HaremOptions.SectionName).Get<HaremOptions>() ?? new HaremOptions();
        services.AddSingleton(haremOptions);

        var altinkaynakOptions =
            configuration.GetSection(AltinkaynakOptions.SectionName).Get<AltinkaynakOptions>()
            ?? new AltinkaynakOptions();

        // Validate Altinkaynak credentials
        if (string.IsNullOrWhiteSpace(altinkaynakOptions.Username))
        {
            throw new InvalidOperationException(
                "Altinkaynak:Username is required. Configure it in appsettings.json or user secrets."
            );
        }

        if (string.IsNullOrWhiteSpace(altinkaynakOptions.Password))
        {
            throw new InvalidOperationException(
                "Altinkaynak:Password is required. Configure it in appsettings.json or user secrets."
            );
        }

        services.AddSingleton(altinkaynakOptions);

        // Named HttpClient for Altinkaynak (best practice for singleton services)
        services.AddHttpClient(
            "Altinkaynak",
            (serviceProvider, client) =>
            {
                var options = serviceProvider.GetRequiredService<AltinkaynakOptions>();
                client.BaseAddress = new Uri(options.Url);
            }
        );

        // Fetcher services (singleton - maintains connection state)
        services.AddSingleton<AltinkaynakFetcher>();
        services.AddSingleton<HaremFetcher>();

        // Background workers
        services.AddHostedService<HaremWorker>();
        services.AddHostedService<AltinkaynakWorker>();

        return services;
    }
}

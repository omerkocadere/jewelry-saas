using Scalar.AspNetCore;

namespace RateAgent.Extensions;

public static class OpenApiConfigurationExtensions
{
    public static IServiceCollection AddOpenApiConfiguration(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer(
                (document, context, cancellationToken) =>
                {
                    document.Info.Title = "RateAgent API";
                    document.Info.Version = "v1";
                    document.Info.Description =
                        "RateAgent Exchange Rate Service - Real-time currency exchange rates from multiple providers";
                    return Task.CompletedTask;
                }
            );
        });
        return services;
    }

    public static WebApplication UseOpenApiConfiguration(this WebApplication app)
    {
        app.MapOpenApi();
        app.MapScalarApiReference(); // /scalar/v1
        return app;
    }
}

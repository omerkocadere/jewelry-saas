using System.Text.Json.Serialization;

namespace KuyumSmart.Api.Extensions;

public static class OpenApiExtensions
{
    public static IServiceCollection AddOpenApiWithSecurity(this IServiceCollection services)
    {
        // Configure JSON options for enum serialization
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer(
                (document, context, cancellationToken) =>
                {
                    document.Info.Title = "KuyumSmart API";
                    document.Info.Version = "v1";
                    document.Info.Description =
                        "KuyumSmart Jewelry Management System API - Comprehensive endpoints for product management, inventory tracking, and business operations";
                    return Task.CompletedTask;
                }
            );
        });
        return services;
    }

    public static WebApplication UseOpenApiWithSecurity(this WebApplication app)
    {
        app.MapOpenApi();
        app.UseSwaggerUi(settings =>
        {
            settings.Path = "/swagger";
            settings.DocumentPath = "/openapi/v1.json";
        });
        return app;
    }
}

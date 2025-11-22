using NSwag;
using NSwag.Generation.Processors.Security;

namespace KuyumSmart.Api.Extensions;

public static class OpenApiExtensions
{
    public static IServiceCollection AddOpenApiWithSecurity(this IServiceCollection services)
    {
        services.AddOpenApi();

        // services.AddEndpointsApiExplorer();
        // services.AddOpenApiDocument(configure =>
        // {
        //     configure.Title = "KuyumSmart Inspection Tool API";
        //     configure.Description =
        //         "Web-based tool for order management, inspections, product listings, and secure integrations.";

        //     // Add JWT Bearer security
        //     configure.AddSecurity(
        //         "JWT",
        //         [],
        //         new OpenApiSecurityScheme
        //         {
        //             Type = OpenApiSecuritySchemeType.ApiKey,
        //             Name = "Authorization",
        //             In = OpenApiSecurityApiKeyLocation.Header,
        //             Description = "Type into the textbox: Bearer {your JWT token}.",
        //         }
        //     );

        //     configure.OperationProcessors.Add(new AspNetCoreOperationSecurityScopeProcessor("JWT"));
        // });

        return services;
    }

    public static WebApplication UseOpenApiWithSecurity(this WebApplication app)
    {
        app.MapOpenApi();
        app.UseSwaggerUi(options =>
        {
            options.DocumentPath = "/openapi/v1.json";
        });

        return app;
    }
}

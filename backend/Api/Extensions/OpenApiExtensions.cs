namespace KuyumSmart.Api.Extensions;

public static class OpenApiExtensions
{
    public static IServiceCollection AddOpenApiWithSecurity(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddOpenApiDocument(configure =>
        {
            configure.Title = "KuyumSmart Inspection Tool API";
            configure.Description =
                "Web-based tool for order management, inspections, product listings, and secure integrations.";
        });

        return services;
    }

    public static WebApplication UseOpenApiWithSecurity(this WebApplication app)
    {
        app.UseOpenApi();
        app.UseSwaggerUi(settings =>
        {
            settings.Path = "/swagger";
        });
        return app;
    }
}

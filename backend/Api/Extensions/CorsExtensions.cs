namespace KuyumSmart.Api.Extensions;

public static class CorsExtensions
{
    public static IServiceCollection AddCorsPolicy(this IServiceCollection services)
    {
        return services.AddCors(options =>
        {
            options.AddPolicy(
                "DevelopmentPolicy",
                policy =>
                {
                    policy
                        .SetIsOriginAllowed(_ => true) // Allow any origin for development/ngrok
                        .AllowAnyMethod()
                        .AllowAnyHeader()
                        // AllowCredentials is CRITICAL for cookie-based auth
                        // Without this, browsers won't send cookies in cross-origin requests
                        // This allows the HttpOnly auth cookies to flow between Angular and API
                        .AllowCredentials();
                }
            );
        });
    }

    public static WebApplication UseCorsPolicy(this WebApplication app)
    {
        app.UseCors("DevelopmentPolicy");

        return app;
    }
}

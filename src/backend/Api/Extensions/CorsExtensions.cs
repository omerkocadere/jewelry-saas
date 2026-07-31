namespace KuyumSmart.Api.Extensions;

public static class CorsExtensions
{
    private const string CorsPolicy = "CorsPolicy";

    private static readonly string[] ExposedHeaders =
    [
        "X-Subscription-Status",
        "X-Access-Level",
        "X-Days-Remaining",
        "X-Is-Trial",
        "X-Is-Vip",
        "X-Session-Takeover", // Used by auth.interceptor to show session-takeover toast on 401
    ];

    public static IServiceCollection AddCorsPolicy(
        this IServiceCollection services,
        IWebHostEnvironment environment,
        IConfiguration configuration
    )
    {
        // Angular and backend share one origin in production (Angular builds into wwwroot and
        // is served by the .NET host), so CORS never triggers on real traffic. Reflect-any-origin
        // + AllowCredentials is handy for cross-origin dev setups (localhost:4200 → localhost:5122,
        // tunnels), but shipping that to production would drop the origin allowlist that guards
        // same-site sibling subdomains — so it's Development-only. Production uses an explicit
        // config allowlist (empty by default, since same-origin needs none).
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        return services.AddCors(options =>
        {
            options.AddPolicy(
                CorsPolicy,
                policy =>
                {
                    if (environment.IsDevelopment())
                        policy.SetIsOriginAllowed(_ => true);
                    else
                        policy.WithOrigins(allowedOrigins);

                    policy.AllowAnyMethod().AllowAnyHeader().AllowCredentials().WithExposedHeaders(ExposedHeaders);
                }
            );
        });
    }

    public static WebApplication UseCorsPolicy(this WebApplication app)
    {
        app.UseCors(CorsPolicy);
        return app;
    }
}

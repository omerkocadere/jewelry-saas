using Microsoft.AspNetCore.HttpOverrides;

namespace KuyumSmart.Api.Extensions;

public static class CorsExtensions
{
    private const string DevelopmentPolicy = "DevelopmentPolicy";
    private const string ProductionPolicy = "ProductionPolicy";

    private static readonly string[] ExposedHeaders =
    [
        "X-Subscription-Status",
        "X-Access-Level",
        "X-Days-Remaining",
        "X-Is-Trial",
        "X-Session-Takeover", // Used by auth.interceptor to show session-takeover toast on 401
    ];

    public static IServiceCollection AddCorsPolicy(this IServiceCollection services, IConfiguration configuration)
    {
        // Production origins are sourced from configuration (never hardcoded).
        // Dev: no value needed — SetIsOriginAllowed(_ => true) is used instead.
        var allowedOrigins = configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];

        return services.AddCors(options =>
        {
            // ── Development ──────────────────────────────────────────────────────────
            // Allows any origin so localhost, ngrok tunnels, and emulators all work
            // without touching config. Never applied in non-Development environments.
            options.AddPolicy(
                DevelopmentPolicy,
                policy =>
                    policy
                        .SetIsOriginAllowed(_ => true) // Allow any origin for development/ngrok
                        .AllowAnyMethod()
                        .AllowAnyHeader()
                        // AllowCredentials is CRITICAL for cookie-based auth
                        // Without this, browsers won't send cookies in cross-origin requests
                        // This allows the HttpOnly auth cookies to flow between Angular and API
                        .AllowCredentials()
                        // CRITICAL: Expose custom headers to JavaScript
                        // Without this, Angular cannot read custom headers from responses
                        // Browser security restricts custom headers unless explicitly exposed via CORS
                        .WithExposedHeaders(ExposedHeaders)
            );

            // ── Production ───────────────────────────────────────────────────────────
            // Strict allow-list from appsettings.Production.json → "AllowedOrigins".
            // AllowCredentials() is required for HttpOnly cookie auth to flow correctly.
            options.AddPolicy(
                ProductionPolicy,
                policy =>
                    policy
                        .WithOrigins(allowedOrigins)
                        .AllowAnyMethod()
                        .AllowAnyHeader()
                        .AllowCredentials()
                        .WithExposedHeaders(ExposedHeaders)
            );
        });
    }

    public static WebApplication UseProxyHeaders(this WebApplication app)
    {
        // Reads X-Forwarded-For (real client IP) and X-Forwarded-Proto (https) from reverse proxy headers.
        // Required when running behind a Linux-based proxy such as AWS ALB + Fargate/App Runner.
        // On Windows IIS (Azure App Service Windows, dedicated IIS server), UseIISIntegration handles
        // this automatically — this middleware is a no-op in those environments.
        //
        // KnownNetworks and KnownProxies are intentionally cleared so the middleware accepts headers
        // from any upstream proxy (e.g. AWS ALB whose IPs change dynamically). This is safe because
        // ALB always appends the real client IP to X-Forwarded-For, so a spoofed header in the chain
        // ends up on the left while ForwardLimit=1 (default) reads only the rightmost (trustworthy) value.
        app.UseForwardedHeaders(
            new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                KnownIPNetworks = { },
                KnownProxies = { },
            }
        );
        return app;
    }

    public static WebApplication UseCorsPolicy(this WebApplication app)
    {
        // Fail fast at startup if AllowedOrigins is missing/empty in non-Development.
        // WithOrigins([]) would silently reject every cross-origin request otherwise.
        if (!app.Environment.IsDevelopment())
        {
            var configuredOrigins = app.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
            if (configuredOrigins.Length == 0)
                throw new InvalidOperationException(
                    "'AllowedOrigins' configuration is required in non-Development environments. "
                        + "Add at least one allowed origin to appsettings.Production.json or environment variables."
                );
        }

        var policy = app.Environment.IsDevelopment() ? DevelopmentPolicy : ProductionPolicy;
        app.UseCors(policy);

        return app;
    }
}

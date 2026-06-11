using Microsoft.AspNetCore.HttpOverrides;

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

    public static IServiceCollection AddCorsPolicy(this IServiceCollection services)
    {
        return services.AddCors(options =>
        {
            // Angular and backend are always served from the same origin in production
            // (Angular is built into wwwroot and served by the .NET host), so CORS is
            // never triggered there. This policy exists for development cross-origin
            // scenarios: localhost:4200 (Angular) → localhost:5122 (API), ngrok tunnels, etc.
            //
            // SetIsOriginAllowed(_ => true) + AllowCredentials() is required for
            // HttpOnly cookie auth to work in cross-origin dev setups.
            // WithExposedHeaders exposes custom subscription/session headers to Angular.
            options.AddPolicy(
                CorsPolicy,
                policy =>
                    policy
                        .SetIsOriginAllowed(_ => true)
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
        app.UseCors(CorsPolicy);
        return app;
    }
}

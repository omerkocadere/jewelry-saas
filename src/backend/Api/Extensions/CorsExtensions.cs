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

    public static WebApplication UseProxyHeaders(this WebApplication app)
    {
        // Reads X-Forwarded-For (real client IP) and X-Forwarded-Proto (https) from reverse proxy headers.
        // Needed behind a Linux-based proxy such as AWS ALB + Fargate/App Runner. On Windows IIS
        // (Azure App Service Windows, dedicated IIS server), UseIISIntegration already does this,
        // so this middleware is a no-op there.
        //
        // KnownNetworks and KnownProxies are cleared on purpose, so the middleware accepts headers
        // from any upstream proxy (e.g. AWS ALB, whose IPs change). This is safe because ALB always
        // appends the real client IP to X-Forwarded-For, so a spoofed header ends up on the left
        // while ForwardLimit=1 reads only the rightmost, trustworthy value.
        app.UseForwardedHeaders(
            new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                KnownIPNetworks = { },
                KnownProxies = { },
                // Set explicitly, not left as default: with KnownProxies cleared, only the rightmost
                // X-Forwarded-For entry (the one the trusted proxy, AWS ALB, adds) is used. This
                // stops a client from spoofing the login rate-limiter's partition key by prepending
                // fake IPs. It only holds if Kestrel is reachable solely through that proxy — direct
                // exposure would reopen the spoof, so keep the host private at the network layer.
                ForwardLimit = 1,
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

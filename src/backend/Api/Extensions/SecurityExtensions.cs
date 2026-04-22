using System.Threading.RateLimiting;
using KuyumSmart.Api.Middleware;

namespace KuyumSmart.Api.Extensions;

public static class SecurityExtensions
{
    public const string SuperAdminPolicy = "SuperAdminOnly";
    public const string TenantAdminPolicy = "TenantAdminOnly";
    public const string TenantAdminOrSuperAdminPolicy = "TenantAdminOrSuperAdmin";

    /// <summary>Rate limiter policy name for the login endpoint.</summary>
    public const string LoginRateLimitPolicy = "login";

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services
            .AddAuthorizationBuilder()
            .AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin))
            .AddPolicy(TenantAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin))
            .AddPolicy(
                TenantAdminOrSuperAdminPolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.SuperAdmin)
            );

        // Rate limiting — protects the login endpoint against brute-force attacks.
        // 10 attempts per minute per IP. No queuing: excess requests fail immediately with 429.
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(
                LoginRateLimitPolicy,
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                            QueueLimit = 0,
                        }
                    )
            );
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        });

        // Configure HSTS for production
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        return services;
    }

    public static WebApplication UseSecurity(this WebApplication app)
    {
        // HSTS - Production only
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        // Rate limiter must be registered before authentication so that brute-force
        // requests are dropped before touching Identity infrastructure.
        app.UseRateLimiter();

        // Authentication & Authorization middleware
        // In Minimal APIs, routing is handled implicitly; these must be called before endpoint mapping.
        app.UseAuthentication();

        // Enrich Serilog LogContext with UserId/TenantId for every authenticated request.
        app.UseMiddleware<LogContextMiddleware>();

        // Subscription status middleware (after authentication, before authorization)
        app.UseMiddleware<SubscriptionStatusMiddleware>();

        app.UseAuthorization();

        return app;
    }
}

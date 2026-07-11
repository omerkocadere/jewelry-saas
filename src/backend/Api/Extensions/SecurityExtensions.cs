using System.Globalization;
using System.Threading.RateLimiting;

namespace KuyumSmart.Api.Extensions;

public static class SecurityExtensions
{
    public const string SuperAdminPolicy = "SuperAdminOnly";
    public const string TenantAdminPolicy = "TenantAdminOnly";
    public const string TenantAdminOrSuperAdminPolicy = "TenantAdminOrSuperAdmin";

    /// <summary>Mirrors the frontend canManageStore() signal: TenantAdmin or StockOfficer.
    /// Use for inventory and transfer endpoints visible to store management roles.</summary>
    public const string CanManageStorePolicy = "CanManageStore";

    /// <summary>CanManageStore roles plus SuperAdmin.
    /// Use for store-scoped endpoints that platform admins must still be able to reach.</summary>
    public const string CanManageStoreOrSuperAdminPolicy = "CanManageStoreOrSuperAdmin";

    /// <summary>Any authenticated tenant-level role (TenantAdmin, StockOfficer, StoreStaff). Use for actions
    /// all store personnel can perform; enforce ownership in the handler for store-scoped roles.</summary>
    public const string AnyTenantRolePolicy = "AnyTenantRole";

    /// <summary>Rate limiter policy name for the login endpoint.</summary>
    public const string LoginRateLimitPolicy = "login";

    /// <summary>Rate limiter policy name for the anonymous self-service registration endpoint.</summary>
    public const string RegisterRateLimitPolicy = "register";

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services
            .AddAuthorizationBuilder()
            .AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin))
            .AddPolicy(TenantAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin))
            .AddPolicy(TenantAdminOrSuperAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin, Roles.SuperAdmin))
            .AddPolicy(CanManageStorePolicy, policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer))
            .AddPolicy(
                CanManageStoreOrSuperAdminPolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer, Roles.SuperAdmin)
            )
            .AddPolicy(
                AnyTenantRolePolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer, Roles.StoreStaff)
            );

        // Rate limiting. No queuing anywhere: excess requests fail right away with 429.
        services.AddRateLimiter(options =>
        {
            // Login — guards against brute-force / credential-stuffing. 10 attempts per
            // minute per IP. Per-account brute-force is also covered by ASP.NET Identity
            // lockout (see IdentityServiceExtensions), so this IP window only needs to
            // blunt bulk attacks, not single-account guessing.
            options.AddPolicy(
                LoginRateLimitPolicy,
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }
                    )
            );

            // Registration — if left anonymous and un-throttled, a script could farm tenants
            // and mint welcome AI-Studio credits (real money at fal.ai) in a loop. A real
            // owner registers once; 5 per hour per IP is generous for shared-NAT offices but
            // still blocks automated farming.
            options.AddPolicy(
                RegisterRateLimitPolicy,
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromHours(1),
                            QueueLimit = 0,
                        }
                    )
            );

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Write a localized ProblemDetails body (instead of an empty 429) through the app's shared
            // IProblemDetailsService, so a rejected request looks like every other error response — same
            // shape, the "code" extension, plus traceId. Serves both the login and register limiters.
            options.OnRejected = async (context, _) =>
            {
                var httpContext = context.HttpContext;
                if (httpContext.Response.HasStarted)
                    return;

                // Advertise the window's reset time so clients back off correctly.
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                    httpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(
                        CultureInfo.InvariantCulture
                    );

                var localizer = httpContext.RequestServices.GetRequiredService<ILocalizer>();
                var problemDetails = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

                await problemDetails.WriteAsync(
                    new ProblemDetailsContext
                    {
                        HttpContext = httpContext,
                        ProblemDetails =
                        {
                            Status = StatusCodes.Status429TooManyRequests,
                            Title = "Too Many Requests",
                            Detail = localizer[
                                "RateLimit.TooManyRequests",
                                "Too many requests. Please wait a moment and try again."
                            ],
                            Extensions = { ["code"] = "RateLimit.TooManyRequests" },
                        },
                    }
                );
            };
        });

        // Configure HSTS for production
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        return services;
    }

    /// <summary>
    /// Applies the security middleware: rate limiting (before auth, to stop brute-force early)
    /// and cookie authentication.
    /// </summary>
    /// <remarks>
    /// HSTS is <b>not</b> applied here on purpose. Call <c>app.UseHsts()</c> at the very
    /// start of the pipeline (right after exception handling) so every response — including
    /// static files — carries the <c>Strict-Transport-Security</c> header.
    /// <para>
    /// The caller must call <c>app.UseAuthorization()</c> after subscription policy
    /// enforcement, so authorization runs with full identity and business-rule context.
    /// </para>
    /// </remarks>
    public static WebApplication UseSecurity(this WebApplication app)
    {
        // Rate limiter must run before authentication, so brute-force requests are
        // dropped before they touch Identity infrastructure.
        app.UseRateLimiter();

        app.UseAuthentication();

        return app;
    }

    /// <summary>
    /// Adds baseline security response headers to every response (API + static SPA assets).
    /// Kept deliberately simple: it covers the well-known low-risk issues (MIME sniffing,
    /// clickjacking, referrer leakage) without a script/style CSP that would break
    /// Angular/PrimeNG inline styles. A full <c>script-src</c>/<c>style-src</c> policy needs its
    /// own testing pass and is out of scope here.
    /// </summary>
    /// <remarks>
    /// Placed early in the pipeline (before static files) so wwwroot assets are covered too.
    /// No <c>Permissions-Policy</c> is set because the SPA genuinely uses the camera for
    /// QR/barcode scanning — a blanket <c>camera=()</c> would break inventory scanning.
    /// </remarks>
    public static WebApplication UseSecurityHeaders(this WebApplication app)
    {
        app.Use(
            async (context, next) =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                // frame-ancestors is the modern version of X-Frame-Options, and the only CSP
                // rule safe to set app-wide without checking every inline style/script.
                headers.ContentSecurityPolicy = "frame-ancestors 'none'";
                await next();
            }
        );

        return app;
    }
}

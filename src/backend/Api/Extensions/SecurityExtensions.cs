using System.Globalization;
using System.Threading.RateLimiting;
using KuyumSmart.Infrastructure.Authentication;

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

    /// <summary>Rate limiter policy for AI Studio render-job creation — throttles per tenant so a
    /// script can't burst the (credit-costing, GPU-backed) render queue within an existing balance.</summary>
    public const string AiGenerationRateLimitPolicy = "ai-generation";

    /// <summary>Rate limiter policy for the anonymous public product-scan lookup — tightens the per-IP
    /// rate to blunt shortcode/barcode enumeration and cross-tenant scraping.</summary>
    public const string PublicScanRateLimitPolicy = "public-scan";

    /// <summary>Rate limiter policy for the anonymous product-image redirect used by the RFID handheld
    /// terminal. Looser than the scan limiter — an operator sweeping a display case pulls a photo per tag
    /// and every device in a store shares one NAT'd IP — but still well under the global per-IP baseline,
    /// because ShortCode possession is the only credential this endpoint asks for.</summary>
    public const string PublicImageRateLimitPolicy = "public-image";

    /// <summary>Rate limiter policy for email-sending Identity endpoints (forgotPassword,
    /// resendConfirmationEmail) — a per-IP cap against inbox-bombing a victim.</summary>
    public const string SensitiveEmailRateLimitPolicy = "sensitive-email";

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
            // Global baseline — applies to every endpoint automatically (runs first; any named
            // policy chains on top and both must pass). This is a volumetric-abuse / DoS backstop,
            // not billing fairness: each authenticated user gets their own generous budget, and
            // anonymous callers are bucketed by real client IP (resolved upstream by UseProxyHeaders).
            // Partitioning per user (not per tenant) keeps a busy multi-staff store — several people
            // running QR inventory scans at once, one HTTP POST per scanned item — from sharing a
            // single bucket and tripping each other. Static SPA assets never reach here (UseStaticFiles
            // short-circuits earlier), and window limiters count an SSE stream once, so open streams
            // don't drain the budget.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    partitionKey: httpContext.User.GetUserId() is int userId
                        ? $"user:{userId}"
                        : $"ip:{ClientIpKey(httpContext)}",
                    factory: _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 300,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 6,
                        QueueLimit = 0,
                    }
                )
            );

            // Named per-endpoint limiters, chained on top of the global baseline. They share one
            // fixed-window shape (FixedWindowByKey) — only the partition key and threshold differ, each
            // tuned to a distinct threat and legitimate-use rate:
            //   login    — brute-force / credential-stuffing (per-account lockout is handled by Identity)
            //   register — anonymous tenant-farming that mints real-money fal.ai welcome credits
            //   scan     — enumerating / scraping another tenant's catalog via an anonymous lookup
            //   image    — same threat, separate budget: the RFID handheld pulls one photo per scanned
            //              tag, so 30/min would break a routine shelf sweep. Sized for the worst legitimate
            //              case — several terminals counting stock behind one NAT'd store IP — which is why
            //              it sits just under the global 300/min baseline rather than near the scan limiter.
            //              Rate is not the access control here: unguessable ShortCodes are, and this is only
            //              the volumetric backstop behind them.
            //   ai-gen   — bursting the credit-costing, GPU-backed render queue within an existing balance
            //              (per tenant, the billing unit — CanManageStore endpoints always carry tenant_id)
            //   email    — inbox-bombing via forgotPassword / resendConfirmationEmail. Path-aware: the
            //              policy rides the whole Identity group (MapIdentityApi is one builder), but only
            //              those two paths are throttled — the rest pass a no-op limiter, so a shared
            //              office IP can't lock a user out of account management via a reset elsewhere.
            options.AddPolicy(LoginRateLimitPolicy, c => FixedWindowByKey(ClientIpKey(c), 10, TimeSpan.FromMinutes(1)));
            options.AddPolicy(RegisterRateLimitPolicy, c => FixedWindowByKey(ClientIpKey(c), 5, TimeSpan.FromHours(1)));
            options.AddPolicy(
                PublicScanRateLimitPolicy,
                c => FixedWindowByKey(ClientIpKey(c), 30, TimeSpan.FromMinutes(1))
            );
            options.AddPolicy(
                PublicImageRateLimitPolicy,
                c => FixedWindowByKey(ClientIpKey(c), 240, TimeSpan.FromMinutes(1))
            );
            options.AddPolicy(
                AiGenerationRateLimitPolicy,
                c =>
                    FixedWindowByKey(
                        c.User.GetTenantId() is int t ? $"tenant:{t}" : ClientIpKey(c),
                        15,
                        TimeSpan.FromMinutes(1)
                    )
            );
            options.AddPolicy(
                SensitiveEmailRateLimitPolicy,
                c =>
                    IsEmailSendingIdentityPath(c.Request.Path.Value)
                        ? FixedWindowByKey(ClientIpKey(c), 5, TimeSpan.FromMinutes(15))
                        : RateLimitPartition.GetNoLimiter<string>("identity-unthrottled")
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
    /// Applies the security middleware: cookie authentication followed by rate limiting.
    /// </summary>
    /// <remarks>
    /// Authentication runs <b>first</b> so the rate limiter can partition authenticated traffic by
    /// user identity (the global limiter buckets per user; the AI-generation policy per tenant).
    /// This does not weaken brute-force protection — the costly Identity work (password verify,
    /// lockout, DB) lives in the login <i>handler</i>, which still runs behind the limiter, and
    /// authenticating an anonymous login POST is cheap (no cookie to validate).
    /// <para>
    /// HSTS is <b>not</b> applied here on purpose. Call <c>app.UseHsts()</c> at the very
    /// start of the pipeline (right after exception handling) so every response — including
    /// static files — carries the <c>Strict-Transport-Security</c> header.
    /// </para>
    /// <para>
    /// The caller must call <c>app.UseAuthorization()</c> after subscription policy
    /// enforcement, so authorization runs with full identity and business-rule context.
    /// </para>
    /// </remarks>
    public static WebApplication UseSecurity(this WebApplication app)
    {
        // Authentication first: populates HttpContext.User so the rate limiter (next) can
        // partition by user/tenant claims for authenticated requests.
        app.UseAuthentication();

        app.UseRateLimiter();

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

    /// <summary>Shared partition shape for the named rate-limit policies: a fixed window with no
    /// queue, so excess requests fail fast with 429 (the localized body comes from the shared
    /// <c>OnRejected</c> handler). Only the partition key and the limit/window differ per policy.</summary>
    private static RateLimitPartition<string> FixedWindowByKey(string partitionKey, int permitLimit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            }
        );

    /// <summary>Partition key for per-IP limiters: the real client IP (resolved upstream by
    /// UseProxyHeaders), falling back to a shared "unknown" bucket when it can't be determined.</summary>
    private static string ClientIpKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>True for the two email-sending Identity endpoints that the sensitive-email limiter
    /// throttles; every other Identity path is left unlimited.</summary>
    private static bool IsEmailSendingIdentityPath(string? path) =>
        path is not null
        && (
            path.EndsWith("/forgotPassword", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/resendConfirmationEmail", StringComparison.OrdinalIgnoreCase)
        );
}

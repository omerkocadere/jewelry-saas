using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Middleware;

[JsonSerializable(typeof(SubscriptionErrorResponse))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class SubscriptionJsonContext : JsonSerializerContext;

public readonly record struct SubscriptionErrorResponse(
    string Title,
    string Code,
    int Status,
    string Detail,
    string Instance
);

/// <summary>
/// Middleware that enforces subscription-based access control.
/// Cache-first: reads status through <see cref="ISubscriptionStatusService"/>, which HybridCache backs.
/// </summary>
/// <remarks>
///
/// <para><b>Access Levels by Status:</b></para>
/// <list type="bullet">
///   <item><description>Active: Full access</description></item>
///   <item><description>Overdue: Full access + warning banner</description></item>
///   <item><description>Suspended: Read-only access</description></item>
///   <item><description>Inactive: Payment page only</description></item>
/// </list>
///
/// <para>Enforced at <see cref="SubscriptionStatusDto.EffectiveAccessLevel"/> — full for a VIP, whatever the
/// status — the same reading the price boards pause on.</para>
/// </remarks>
public sealed partial class SubscriptionStatusMiddleware(
    RequestDelegate next,
    ILogger<SubscriptionStatusMiddleware> logger
)
{
    private const string HeaderSubscriptionStatus = "X-Subscription-Status";
    private const string HeaderAccessLevel = "X-Access-Level";
    private const string HeaderDaysRemaining = "X-Days-Remaining";
    private const string HeaderIsTrial = "X-Is-Trial";
    private const string HeaderIsVip = "X-Is-Vip";

    // Whitelist: Endpoints that are always accessible regardless of subscription status
    private static readonly string[] WhitelistedPaths =
    [
        "/api/subscriptions", // View subscription info + record payment (payment page must load even when Inactive)
        "/api/users/login",
        "/api/users/register",
        "/api/users/profile",
        "/api/users/logout",
        "/api/impersonation",
        "/swagger/",
        // A TV's own endpoints. The screen decides its pause itself (GetPriceScreenQuery), and the session
        // this gate sees there is whatever staff login the TV's browser also holds — not the TV.
        "/api/pricescreens/screen",
    ];

    // Whitelist: single endpoints, exactly — one method on one whole path, matched in any casing.
    private static readonly (string Method, string Path)[] WhitelistedEndpoints =
    [
        // A security act is never gated by billing: whatever the tenant owes, its users can change their own password.
        (HttpMethods.Post, "/api/users/change-password"),
    ];

    // Read-only endpoints (GET requests that don't modify data)
    // Suspended users can view these resources but cannot modify them
    private static readonly string[] ReadOnlyPaths =
    [
        "/api/products",
        "/api/stores",
        "/api/users", // View user list and profile
        "/api/subscriptions", // View subscription status, usage, etc.
        "/api/tenantcategorysettings", // View category settings
        // The app's live board: a suspended tenant still sees its prices, as its TV in the window does.
        "/api/pricescreens/live",
        // The online orders — for a tenant that bought only them, all there is to read. Connecting, replacing and
        // removing the store are writes, and stay closed.
        "/api/marketplace",
        // The tracking panel likewise: a suspended tenant still reads its orders, and enters or changes none.
        "/api/order-tracking",
        // Whether the tenant's ikas store is connected — read by both screens above. Connecting is a write.
        "/api/integrations/ikas",
        // How the tenant invoices: read by the settings screen whatever the plan. Changing them is a write.
        "/api/invoicing",
    ];

    public async Task InvokeAsync(
        HttpContext context,
        ISubscriptionStatusService statusService,
        ICurrentUser currentUser,
        ILocalizer localizer
    )
    {
        // 1. Technical bypass: CORS preflight, favicon — skip entirely.
        if (IsTechnicalBypass(context))
        {
            await next(context);
            return;
        }

        // 2. Non-tenant users: skip subscription processing entirely.
        //    Unauthenticated users are handled by auth middleware; SuperAdmins have no tenant.
        if (context.User.Identity?.IsAuthenticated != true || !currentUser.TenantId.HasValue)
        {
            await next(context);
            return;
        }

        // At this point, we know the user is Authenticated and has a Tenant.
        var tenantId = currentUser.TenantId.Value;

        // 3. Cache-first status retrieval.
        //    Wrapped in try/catch: a subscription DB failure must not block login/logout/profile.
        SubscriptionStatusDto? status = null;
        try
        {
            status = await statusService.GetStatusAsync(tenantId, context.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogSubscriptionStatusFetchFailed(logger, ex, tenantId);
        }

        // 4. Always append status headers for the frontend SubscriptionStore (when available).
        //    This ensures the first APP_INITIALIZER response (/api/users/profile)
        //    also carries subscription state, preventing a flash of empty menu.
        if (status is not null)
            AppendCustomHeaders(context.Response, status);

        // 5. Whitelisted paths: allow access regardless of subscription status (or DB failure).
        if (IsWhitelisted(context.Request))
        {
            await next(context);
            return;
        }

        // 6. If status fetch failed, deny access to non-whitelisted paths with 503.
        if (status is null)
        {
            await WriteErrorResponseAsync(
                context,
                StatusCodes.Status503ServiceUnavailable,
                "Subscription.ServiceUnavailable",
                "Subscription service is temporarily unavailable. Please try again later.",
                localizer
            );
            return;
        }

        // 7. Enforce access control for non-whitelisted paths, at the level VIP leaves — the same reading the
        //    price boards pause on. Headers are already set (step 4), so the frontend SubscriptionStore still
        //    receives IsVip=true and can suppress banners/notifications on the client side.
        await EnforceAccessPolicyAsync(context, status.EffectiveAccessLevel(), tenantId, localizer);
    }

    /// <summary>
    /// Technical checks that should bypass all subscription logic (no headers, no enforcement).
    /// </summary>
    private static bool IsTechnicalBypass(HttpContext context)
    {
        if (context.Request.Method == HttpMethods.Options)
            return true;
        if (
            context.Request.Path.Value is { } p
            && p.AsSpan().EndsWith("favicon.ico", StringComparison.OrdinalIgnoreCase)
        )
            return true;

        // Non-API paths are SPA routes (Angular client-side navigation).
        // These must always pass through so the browser receives index.html.
        // Subscription enforcement for actual data lives in the /api/* handlers above.
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static void AppendCustomHeaders(HttpResponse response, SubscriptionStatusDto status)
    {
        response.Headers[HeaderSubscriptionStatus] = status.Status.ToString();
        response.Headers[HeaderAccessLevel] = status.AccessLevel.ToString();
        response.Headers[HeaderIsTrial] = status.IsTrial.ToString().ToLowerInvariant();
        response.Headers[HeaderIsVip] = status.IsVip.ToString().ToLowerInvariant();

        // Set days remaining (meaning depends on status: Active=period end, Overdue=grace end, Suspended=suspension end)
        if (status.DaysRemaining.HasValue)
            response.Headers[HeaderDaysRemaining] = status.DaysRemaining.Value.ToString();
    }

    private async Task EnforceAccessPolicyAsync(
        HttpContext context,
        AccessLevel accessLevel,
        int tenantId,
        ILocalizer localizer
    )
    {
        switch (accessLevel)
        {
            case AccessLevel.Full:
                await next(context);
                break;

            case AccessLevel.ReadOnly:
                if (IsReadOnlyAllowed(context))
                {
                    await next(context);
                }
                else
                {
                    LogSuspendedWriteAttempt(
                        logger,
                        LogCodes.SubWriteBlocked,
                        tenantId,
                        context.Request.Path.Value!,
                        context.Request.Method
                    );

                    await WriteErrorResponseAsync(
                        context,
                        StatusCodes.Status403Forbidden,
                        "Subscription.Suspended.WriteAttempt",
                        "Write operations are not allowed for suspended subscriptions.",
                        localizer
                    );
                }
                break;

            case AccessLevel.PaymentOnly:
                LogInactiveAccessAttempt(logger, LogCodes.SubInactive, tenantId, context.Request.Path.Value!);

                await WriteErrorResponseAsync(
                    context,
                    StatusCodes.Status402PaymentRequired,
                    "Subscription.Inactive",
                    "Active subscription required to access this resource.",
                    localizer
                );
                break;

            // Defensiveness: Unknown AccessLevel values should deny access in security middleware
            default:
                LogUnhandledAccessLevel(logger, tenantId, accessLevel, context.Request.Path.Value!);

                await WriteErrorResponseAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "Subscription.AccessDenied",
                    "Access denied due to unhandled subscription access level.",
                    localizer
                );
                break;
        }
    }

    private static async Task WriteErrorResponseAsync(
        HttpContext context,
        int statusCode,
        string code,
        string detail,
        ILocalizer localizer
    )
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var response = new SubscriptionErrorResponse(
            Title: code,
            Code: code,
            Status: statusCode,
            Detail: localizer[code, detail],
            Instance: context.Request.Path.Value ?? string.Empty
        );

        // RequestAborted, not None: if the caller has already disconnected there is nobody left to read this
        // error body, so the write should stop rather than hold the response open to finish it.
        // contentType null because it is already set above; the JsonTypeInfo overload takes it before the token.
        await context.Response.WriteAsJsonAsync(
            response,
            SubscriptionJsonContext.Default.SubscriptionErrorResponse,
            contentType: null,
            cancellationToken: context.RequestAborted
        );
    }

    private static bool IsReadOnlyAllowed(HttpContext context)
    {
        // GET and HEAD are safe/idempotent — HEAD is semantically identical to GET without a body.
        // Blocking HEAD would break CDN revalidation, conditional request flows, and OpenAPI tooling.
        return (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            && IsReadOnlyPath(context.Request.Path);
    }

    private static bool IsWhitelisted(HttpRequest request) =>
        WhitelistedPaths.Any(p => request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase))
        || WhitelistedEndpoints.Any(endpoint =>
            HttpMethods.Equals(request.Method, endpoint.Method)
            && string.Equals(request.Path.Value?.TrimEnd('/'), endpoint.Path, StringComparison.OrdinalIgnoreCase)
        );

    private static bool IsReadOnlyPath(PathString path) =>
        ReadOnlyPaths.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    [LoggerMessage(LogLevel.Error, "Failed to retrieve subscription status for tenant {TenantId}")]
    private static partial void LogSubscriptionStatusFetchFailed(ILogger logger, Exception exception, int tenantId);

    [LoggerMessage(
        LogLevel.Warning,
        "Suspended user attempted write operation [{LogCode}]. TenantId: {TenantId}, Path: {Path}, Method: {Method}"
    )]
    private static partial void LogSuspendedWriteAttempt(
        ILogger logger,
        string logCode,
        int tenantId,
        string path,
        string method
    );

    [LoggerMessage(
        LogLevel.Warning,
        "Inactive subscription access attempt [{LogCode}]. TenantId: {TenantId}, Path: {Path}"
    )]
    private static partial void LogInactiveAccessAttempt(ILogger logger, string logCode, int tenantId, string path);

    [LoggerMessage(
        LogLevel.Error,
        "Unhandled AccessLevel encountered. TenantId: {TenantId}, AccessLevel: {AccessLevel}, Path: {Path}"
    )]
    private static partial void LogUnhandledAccessLevel(
        ILogger logger,
        int tenantId,
        AccessLevel accessLevel,
        string path
    );
}

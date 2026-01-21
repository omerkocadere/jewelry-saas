using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Middleware;

[JsonSerializable(typeof(SubscriptionErrorResponse))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class SubscriptionJsonContext : JsonSerializerContext;

public readonly record struct SubscriptionErrorResponse(string Title, int Status, string Detail, string Instance);

/// <summary>
/// Middleware that enforces subscription-based access control.
/// Uses cache-first approach: reads status from IDistributedCache (in-memory for now, Redis-ready).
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
/// </remarks>
public sealed partial class SubscriptionStatusMiddleware(
    RequestDelegate next,
    ILogger<SubscriptionStatusMiddleware> logger
)
{
    private const string HeaderSubscriptionStatus = "X-Subscription-Status";
    private const string HeaderAccessLevel = "X-Access-Level";
    private const string HeaderDaysUntilExpiry = "X-Days-Until-Expiry";
    private const string HeaderIsTrial = "X-Is-Trial";

    // Whitelist: Endpoints that are always accessible regardless of subscription status
    private static readonly string[] WhitelistedPaths =
    [
        "/api/subscriptions/payment",
        "/api/users/identity/login",
        "/api/users/identity/refresh",
        "/api/users/register",
        "/api/users/profile", // User profile - needed for app initialization
        "/swagger/",
    ];

    // Read-only endpoints (GET requests that don't modify data)
    private static readonly string[] ReadOnlyPaths = ["/api/products", "/api/stores", "/api/users/profile"];

    public async Task InvokeAsync(
        HttpContext context,
        ISubscriptionStatusService statusService,
        ICurrentUser currentUser
    )
    {
        // 1. Check if we should skip subscription validation entirely.
        // This consolidates technical checks (CORS, Favicon) and business checks (Whitelist, Auth).
        if (ShouldSkipValidation(context, currentUser))
        {
            await next(context);
            return;
        }

        // At this point, we know the user is Authenticated, has a Tenant, and is targeting a protected endpoint.
        var tenantId = currentUser.TenantId!.Value;

        // 2. Cache-first status retrieval
        var status = await statusService.GetStatusAsync(tenantId);

        // 3. Append status headers for the client (Frontend usage)
        AppendCustomHeaders(context.Response, status);

        // 4. Enforce Access Control
        await EnforceAccessPolicyAsync(context, status.AccessLevel, tenantId);
    }

    /// <summary>
    /// Consolidates all "Exit Early" logic to keep InvokeAsync clean.
    /// </summary>
    private static bool ShouldSkipValidation(HttpContext context, ICurrentUser currentUser)
    {
        // Technical checks: CORS Preflight and Favicon
        if (context.Request.Method == HttpMethods.Options)
            return true;
        if (
            context.Request.Path.Value is { } p
            && p.AsSpan().EndsWith("favicon.ico", StringComparison.OrdinalIgnoreCase)
        )
            return true;

        // Business checks: Whitelisted paths
        if (IsWhitelisted(context.Request.Path))
            return true;

        // Security checks: Unauthenticated users (let Auth middleware handle it) or SuperAdmins (no tenant)
        if (context.User.Identity?.IsAuthenticated != true)
            return true;
        if (!currentUser.TenantId.HasValue)
            return true;

        return false;
    }

    private static void AppendCustomHeaders(HttpResponse response, SubscriptionStatusInfo status)
    {
        response.Headers.Append(HeaderSubscriptionStatus, status.Status.ToString());
        response.Headers.Append(HeaderAccessLevel, status.AccessLevel.ToString());
        response.Headers.Append(HeaderIsTrial, status.IsTrial.ToString().ToLowerInvariant());

        // Send the appropriate days value based on status
        // Active users care about PeriodEnd, Overdue/Suspended care about GraceEnd
        var relevantDays = status.Status switch
        {
            SubscriptionStatus.Active => status.DaysUntilPeriodEnd,
            SubscriptionStatus.Overdue or SubscriptionStatus.Suspended => status.DaysUntilGraceEnd,
            _ => null,
        };

        if (relevantDays.HasValue)
        {
            response.Headers.Append(HeaderDaysUntilExpiry, relevantDays.Value.ToString());
        }
    }

    private async Task EnforceAccessPolicyAsync(HttpContext context, AccessLevel accessLevel, int tenantId)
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
                    LogSuspendedWriteAttempt(logger, tenantId, context.Request.Path.Value!, context.Request.Method);

                    await WriteErrorResponseAsync(
                        context,
                        StatusCodes.Status403Forbidden,
                        "Subscription.Suspended.WriteAttempt",
                        "Write operations are not allowed for suspended subscriptions."
                    );
                }
                break;

            case AccessLevel.PaymentOnly:
                LogInactiveAccessAttempt(logger, tenantId, context.Request.Path.Value!);

                await WriteErrorResponseAsync(
                    context,
                    StatusCodes.Status402PaymentRequired,
                    "Subscription.Inactive",
                    "Active subscription required to access this resource."
                );
                break;

            // Defensiveness: Unknown AccessLevel values should deny access in security middleware
            default:
                LogUnhandledAccessLevel(logger, tenantId, accessLevel, context.Request.Path.Value!);

                await WriteErrorResponseAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "Subscription.AccessDenied",
                    "Access denied due to unhandled subscription access level."
                );
                break;
        }
    }

    private static async Task WriteErrorResponseAsync(HttpContext context, int statusCode, string title, string detail)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var response = new SubscriptionErrorResponse(
            Title: title,
            Status: statusCode,
            Detail: detail,
            Instance: context.Request.Path.Value ?? string.Empty
        );

        await context.Response.WriteAsJsonAsync(response, SubscriptionJsonContext.Default.SubscriptionErrorResponse);
    }

    private static bool IsReadOnlyAllowed(HttpContext context)
    {
        // Only GET requests are allowed for ReadOnly status, and only on specific paths
        return HttpMethods.IsGet(context.Request.Method) && IsReadOnlyPath(context.Request.Path);
    }

    private static bool IsWhitelisted(PathString path) =>
        WhitelistedPaths.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    private static bool IsReadOnlyPath(PathString path) =>
        ReadOnlyPaths.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Suspended user attempted write operation. TenantId: {TenantId}, Path: {Path}, Method: {Method}"
    )]
    private static partial void LogSuspendedWriteAttempt(ILogger logger, int tenantId, string path, string method);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Inactive subscription access attempt. TenantId: {TenantId}, Path: {Path}"
    )]
    private static partial void LogInactiveAccessAttempt(ILogger logger, int tenantId, string path);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Unhandled AccessLevel encountered. TenantId: {TenantId}, AccessLevel: {AccessLevel}, Path: {Path}"
    )]
    private static partial void LogUnhandledAccessLevel(
        ILogger logger,
        int tenantId,
        AccessLevel accessLevel,
        string path
    );
}

using KuyumSmart.Api.Middleware;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Pipeline extensions for subscription-based access policy enforcement.
/// </summary>
public static class SubscriptionPolicyExtensions
{
    /// <summary>
    /// Registers <see cref="SubscriptionStatusMiddleware"/> to enforce subscription-based
    /// access control on all tenant-scoped requests.
    /// <para>
    /// Access levels: <c>Full</c> → unrestricted access,
    /// <c>ReadOnly</c> → read (GET) operations only,
    /// <c>PaymentOnly</c> → payment endpoints only.
    /// </para>
    /// <para>
    /// Must be registered <b>after</b> <c>UseAuthentication()</c> (tenant identity required)
    /// and <b>before</b> <c>UseAuthorization()</c> (subscription gates take precedence over policies).
    /// </para>
    /// </summary>
    public static WebApplication UseSubscriptionPolicy(this WebApplication app)
    {
        app.UseMiddleware<SubscriptionStatusMiddleware>();
        return app;
    }
}

using System.Security.Claims;
using KuyumSmart.Api.Middleware;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.TestSupport;

/// <summary><see cref="SubscriptionStatusMiddleware"/> asked about one request, from a signed-in tenant at one access level.</summary>
internal static class SubscriptionGate
{
    /// <summary>Whether a request of <paramref name="method"/> to <paramref name="path"/> gets past the gate to its endpoint.</summary>
    public static async Task<bool> LetsThroughAsync(string method, string path, AccessLevel level)
    {
        var reached = false;
        var middleware = new SubscriptionStatusMiddleware(
            _ =>
            {
                reached = true;
                return Task.CompletedTask;
            },
            NullLogger<SubscriptionStatusMiddleware>.Instance
        );

        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", "7")], "Identity.Application")),
        };
        context.Request.Method = method;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(
            context,
            new FixedSubscription(level, SubscriptionStatus.Overdue),
            FakeCurrentUser.OnTenant(7),
            new FakeLocalizer()
        );
        return reached;
    }
}

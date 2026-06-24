using Hangfire;
using Hangfire.Dashboard;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Hangfire dashboard exposure + recurring job registration for AI Studio background work.
/// </summary>
public static class HangfireExtensions
{
    public static WebApplication UseAiStudioBackgroundJobs(this WebApplication app)
    {
        // Dashboard at /hangfire — SuperAdmin only. Must be registered after authentication/authorization
        // middleware so HttpContext.User is populated, and before the SPA fallback so it isn't swallowed.
        app.UseHangfireDashboard(
            "/hangfire",
            new DashboardOptions { Authorization = [new SuperAdminDashboardAuthorizationFilter()] }
        );

        // Daily credit-lot expiry sweep (single execution across all instances, unlike a per-instance
        // BackgroundService). One immediate run on startup catches lots that lapsed while the app was down.
        RecurringJob.AddOrUpdate<ICreditExpirySweeper>(
            "credit-lot-expiry",
            sweeper => sweeper.SweepAsync(CancellationToken.None),
            Cron.Daily
        );

        BackgroundJob.Enqueue<ICreditExpirySweeper>(sweeper => sweeper.SweepAsync(CancellationToken.None));

        return app;
    }
}

/// <summary>Restricts the Hangfire dashboard to authenticated SuperAdmin users.</summary>
internal sealed class SuperAdminDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var user = context.GetHttpContext().User;
        return user.Identity?.IsAuthenticated == true && user.IsInRole(Roles.SuperAdmin);
    }
}

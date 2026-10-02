using Hangfire;
using Hangfire.Dashboard;

namespace KuyumSmart.Api.Extensions;

/// <summary>Hangfire dashboard exposure. The recurring jobs are registered by <c>RecurringJobsKeeper</c>.</summary>
public static class HangfireExtensions
{
    public static WebApplication UseBackgroundJobs(this WebApplication app)
    {
        // Dashboard at /hangfire — SuperAdmin only. Must be registered after authentication/authorization
        // middleware so HttpContext.User is populated, and before the SPA fallback so it isn't swallowed.
        app.UseHangfireDashboard(
            "/hangfire",
            new DashboardOptions { Authorization = [new SuperAdminDashboardAuthorizationFilter()] }
        );

        // The recurring jobs are registered — and kept registered — by RecurringJobsKeeper (Infrastructure).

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

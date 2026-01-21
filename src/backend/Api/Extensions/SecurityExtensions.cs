using KuyumSmart.Api.Middleware;

namespace KuyumSmart.Api.Extensions;

public static class SecurityExtensions
{
    public const string SuperAdminPolicy = "SuperAdminOnly";
    public const string TenantAdminPolicy = "TenantAdminOnly";
    public const string TenantAdminOrTenantStaffPolicy = "TenantAdminOrTenantStaff";
    public const string TenantAdminOrSuperAdminPolicy = "TenantAdminOrSuperAdmin";

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services.AddAuthorizationBuilder().AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin));
        services
            .AddAuthorizationBuilder()
            .AddPolicy(TenantAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin));
        services
            .AddAuthorizationBuilder()
            .AddPolicy(
                TenantAdminOrSuperAdminPolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.SuperAdmin)
            );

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

        // Authentication & Authorization middleware
        // In Minimal APIs, routing is handled implicitly; these must be called before endpoint mapping.
        app.UseAuthentication();

        // Subscription status middleware (after authentication, before authorization)
        app.UseMiddleware<SubscriptionStatusMiddleware>();

        app.UseAuthorization();

        return app;
    }
}

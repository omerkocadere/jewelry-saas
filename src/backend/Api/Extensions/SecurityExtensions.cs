namespace KuyumSmart.Api.Extensions;

public static class SecurityExtensions
{
    public const string SuperAdminPolicy = "SuperAdminOnly";
    public const string AdminPolicy = "AdminOnly";
    public const string AdminOrSuperAdminPolicy = "AdminOrSuperAdmin";

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services.AddAuthorizationBuilder().AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin));
        services.AddAuthorizationBuilder().AddPolicy(AdminPolicy, policy => policy.RequireRole(Roles.Admin));
        services
            .AddAuthorizationBuilder()
            .AddPolicy(AdminOrSuperAdminPolicy, policy => policy.RequireRole(Roles.Admin, Roles.SuperAdmin));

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
        app.UseAuthorization();

        return app;
    }
}

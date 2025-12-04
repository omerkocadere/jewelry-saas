namespace KuyumSmart.Api.Extensions;

public static class SecurityExtensions
{
    /// <summary>
    /// Authorization policy for SuperAdmin-only endpoints.
    /// </summary>
    public const string SuperAdminPolicy = "SuperAdminOnly";

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services.AddAuthorizationBuilder().AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin));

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

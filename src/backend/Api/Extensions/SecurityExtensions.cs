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

    /// <summary>
    /// A paired TV, under its own cookie scheme and that scheme alone — naming a second scheme here would
    /// merge its identity with the staff session's (see <see cref="PriceScreenAuthentication"/>).
    /// </summary>
    public const string PriceScreenPolicy = "PriceScreen";

    /// <summary>The roles <see cref="TenantAdminPolicy"/> admits.</summary>
    /// <remarks>Also read by the rate budgets a tenant shares (<c>RateLimitingExtensions</c>), so only a caller the
    /// policy lets through spends one.</remarks>
    public static readonly IReadOnlyList<string> TenantAdminRoles = [Roles.TenantAdmin];

    /// <summary>The roles <see cref="CanManageStorePolicy"/> admits.</summary>
    /// <remarks>Read by the tenant-shared rate budgets too, as <see cref="TenantAdminRoles"/>.</remarks>
    public static readonly IReadOnlyList<string> CanManageStoreRoles = [Roles.TenantAdmin, Roles.StockOfficer];

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services
            .AddAuthorizationBuilder()
            .AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin))
            .AddPolicy(TenantAdminPolicy, policy => policy.RequireRole(TenantAdminRoles))
            .AddPolicy(TenantAdminOrSuperAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin, Roles.SuperAdmin))
            .AddPolicy(CanManageStorePolicy, policy => policy.RequireRole(CanManageStoreRoles))
            .AddPolicy(
                CanManageStoreOrSuperAdminPolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer, Roles.SuperAdmin)
            )
            .AddPolicy(
                AnyTenantRolePolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer, Roles.StoreStaff)
            )
            .AddPolicy(
                PriceScreenPolicy,
                policy =>
                    policy
                        .AddAuthenticationSchemes(PriceScreenAuthentication.Scheme)
                        .RequireAuthenticatedUser()
                        .RequireClaim(ClaimsPrincipalExtensions.PriceScreenIdClaimType)
            );

        // Configure HSTS for production
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        return services;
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
}

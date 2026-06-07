using System.Threading.RateLimiting;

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
    /// Use for endpoints that are operationally store-scoped but must remain accessible to platform administrators.</summary>
    public const string CanManageStoreOrSuperAdminPolicy = "CanManageStoreOrSuperAdmin";

    /// <summary>Any authenticated tenant-level role (TenantAdmin, StockOfficer, StoreStaff). Use for actions
    /// all store personnel can perform; enforce ownership in the handler for store-scoped roles.</summary>
    public const string AnyTenantRolePolicy = "AnyTenantRole";

    /// <summary>Rate limiter policy name for the login endpoint.</summary>
    public const string LoginRateLimitPolicy = "login";

    public static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // Configure authorization policies
        services
            .AddAuthorizationBuilder()
            .AddPolicy(SuperAdminPolicy, policy => policy.RequireRole(Roles.SuperAdmin))
            .AddPolicy(TenantAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin))
            .AddPolicy(TenantAdminOrSuperAdminPolicy, policy => policy.RequireRole(Roles.TenantAdmin, Roles.SuperAdmin))
            .AddPolicy(CanManageStorePolicy, policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer))
            .AddPolicy(
                CanManageStoreOrSuperAdminPolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer, Roles.SuperAdmin)
            )
            .AddPolicy(
                AnyTenantRolePolicy,
                policy => policy.RequireRole(Roles.TenantAdmin, Roles.StockOfficer, Roles.StoreStaff)
            );

        // Rate limiting — protects the login endpoint against brute-force attacks.
        // 10 attempts per minute per IP. No queuing: excess requests fail immediately with 429.
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(
                LoginRateLimitPolicy,
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }
                    )
            );
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        });

        // Configure HSTS for production
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        return services;
    }

    /// <summary>
    /// Applies the security middleware: rate limiting (before auth to stop brute-force early)
    /// and cookie authentication.
    /// </summary>
    /// <remarks>
    /// HSTS is intentionally <b>not</b> applied here. Call <c>app.UseHsts()</c> at the very
    /// start of the pipeline (immediately after exception handling) so that all responses —
    /// including static files — carry the <c>Strict-Transport-Security</c> header.
    /// <para>
    /// The caller is responsible for invoking <c>app.UseAuthorization()</c> after subscription
    /// policy enforcement so that authorization runs with full identity and business-rule context.
    /// </para>
    /// </remarks>
    public static WebApplication UseSecurity(this WebApplication app)
    {
        // Rate limiter must be registered before authentication so that brute-force
        // requests are dropped before touching Identity infrastructure.
        app.UseRateLimiter();

        app.UseAuthentication();

        return app;
    }
}

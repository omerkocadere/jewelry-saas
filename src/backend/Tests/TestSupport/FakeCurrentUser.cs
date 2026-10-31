using KuyumSmart.Application.Common.Interfaces.Authentication;
// Aliased because ICurrentUser.Roles is a member of this very class — unaliased, every mention below
// binds to that property instead of the constants.
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// An authenticated TenantAdmin on tenant 1 — enough of an <see cref="ICurrentUser"/> for
/// <c>ApplicationDbContext</c>'s global query filters to compose, which is all a model-only test
/// needs.
/// </summary>
/// <remarks>
/// Only the members that change an answer are settable: whether anyone is signed in, which tenant the
/// request belongs to, which role it carries, and — for a store-bound role, whose drawers are the ones
/// assigned to them — which user it is. Everything else is a fixed value and nothing here models a real
/// session.
/// </remarks>
internal sealed class FakeCurrentUser : ICurrentUser
{
    /// <summary>The tenant this session stands in unless it is told otherwise.</summary>
    /// <remarks>
    /// <see cref="SqlServerFixture"/> writes its row before any test runs, so a test that seeds through the default
    /// session, or names this tenant, finds it there whatever ran before it.
    /// </remarks>
    public const int DefaultTenant = 1;

    /// <summary>The same TenantAdmin, standing in another tenant.</summary>
    public static FakeCurrentUser OnTenant(int tenantId) => new() { TenantId = tenantId };

    /// <summary>The TenantAdmin of a tenant of its own, so a test on the shared database never meets another's rows.</summary>
    public static FakeCurrentUser ATenant() => new() { TenantId = Random.Shared.Next(100_000, int.MaxValue) };

    /// <summary>
    /// A platform admin: authenticated, and belonging to no tenant at all.
    /// </summary>
    /// <remarks>
    /// The case worth having a name for. With no tenant, the global tenant filter reads no tenant's rows,
    /// so anything that reads a per-tenant table for this caller has to say what it means by "no tenant":
    /// the platform reads across tenants on purpose (<c>AcrossTenants()</c>), and every other answer is "no rows".
    /// </remarks>
    public static FakeCurrentUser SuperAdmin() => new() { TenantId = null, Role = AppRoles.SuperAdmin };

    /// <summary>Nobody signed in: a label opened on a stranger's phone, a handheld with only its device key.</summary>
    public static FakeCurrentUser Anonymous() =>
        new()
        {
            TenantId = null,
            UserId = null,
            IsAuthenticated = false,
        };

    /// <summary>The single role this session carries.</summary>
    public string Role { get; init; } = AppRoles.TenantAdmin;

    public int? TenantId { get; init; } = DefaultTenant;

    /// <summary>
    /// Which user this is. Only a store-bound role's answers depend on it; a SQL test that needs one
    /// takes it from <see cref="CounterSeller"/>, whose user really exists.
    /// </summary>
    public int? UserId { get; init; } = 1;

    public string? UserName => "test";
    public string? Email => "test@example.com";
    public string? FirstName => "Test";
    public string? LastName => "User";
    public string? PhoneNumber => null;
    public IEnumerable<string> Roles => [Role];
    public bool IsAuthenticated { get; init; } = true;
    public bool IsTenantAdmin => Role == AppRoles.TenantAdmin;
    public bool IsSuperAdmin => Role == AppRoles.SuperAdmin;
    public bool IsStoreStaff => Role == AppRoles.StoreStaff;
    public bool IsStockOfficer => Role == AppRoles.StockOfficer;

    /// <summary>
    /// The branch a store-bound role belongs to. Null for an admin, who stands in none.
    /// </summary>
    /// <remarks>
    /// Settable because it changes an answer on its own: a handler that narrows the shelves to the
    /// caller's branch reads nothing at all for a seller who belongs to no branch, which is the right
    /// behaviour and the wrong fixture for anything downstream of it.
    /// </remarks>
    public int? StoreId { get; init; }

    /// <summary>The SuperAdmin acting as this user, when the session is an impersonation.</summary>
    public int? ImpersonatorId { get; init; }
}

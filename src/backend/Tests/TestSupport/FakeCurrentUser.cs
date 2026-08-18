using KuyumSmart.Application.Common.Interfaces.Authentication;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// An authenticated TenantAdmin on tenant 1 — enough of an <see cref="ICurrentUser"/> for
/// <c>ApplicationDbContext</c>'s global query filters to compose, which is all a model-only test
/// needs. Every member is a fixed value; nothing here is meant to model a real session.
/// </summary>
internal sealed class FakeCurrentUser : ICurrentUser
{
    public int? UserId => 1;
    public string? UserName => "test";
    public string? Email => "test@example.com";
    public string? FirstName => "Test";
    public string? LastName => "User";
    public string? PhoneNumber => null;
    public IEnumerable<string> Roles => ["TenantAdmin"];
    public bool IsAuthenticated => true;
    public bool IsTenantAdmin => true;
    public bool IsSuperAdmin => false;
    public bool IsStoreStaff => false;
    public bool IsStockOfficer => false;
    public int? TenantId => 1;
    public int? StoreId => null;
    public int? ImpersonatorId => null;
}

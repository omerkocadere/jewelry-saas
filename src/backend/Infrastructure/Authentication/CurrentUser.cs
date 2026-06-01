using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Infrastructure.Authentication;

internal sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public int? UserId => httpContextAccessor.HttpContext?.User.GetUserId();

    public string? UserName => httpContextAccessor.HttpContext?.User.GetUserName();

    public string? Email => httpContextAccessor.HttpContext?.User.GetEmail();

    public string? FirstName => httpContextAccessor.HttpContext?.User.GetFirstName();

    public string? LastName => httpContextAccessor.HttpContext?.User.GetLastName();

    public string? PhoneNumber => httpContextAccessor.HttpContext?.User.GetPhoneNumber();

    public IEnumerable<string> Roles => httpContextAccessor.HttpContext?.User.GetRoles() ?? [];

    public bool IsAuthenticated => httpContextAccessor.HttpContext?.User.IsAuthenticated() ?? false;

    public int? TenantId => httpContextAccessor.HttpContext?.User.GetTenantId();

    public bool IsTenantAdmin => httpContextAccessor.HttpContext?.User.IsTenantAdmin() ?? false;

    public bool IsSuperAdmin => httpContextAccessor.HttpContext?.User.IsSuperAdmin() ?? false;

    public bool IsStoreStaff => httpContextAccessor.HttpContext?.User.IsStoreStaff() ?? false;

    public bool IsStockOfficer => httpContextAccessor.HttpContext?.User.IsStockOfficer() ?? false;

    public int? StoreId => httpContextAccessor.HttpContext?.User.GetStoreId();

    public int? ImpersonatorId => httpContextAccessor.HttpContext?.User.GetImpersonatorId();
}

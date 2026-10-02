using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Data;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The one member an audience reads — who holds a role — over the test's own context, the shape
/// <c>UserManagerService</c> gives it. Everything else throws, so a test that starts leaning on another member says so.
/// </summary>
internal sealed class RoleQueries(ApplicationDbContext db) : IUserManager
{
    public IQueryable<int> GetUserIdsByRoleQueryable(string roleName) =>
        db
            .UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.NormalizedName })
            .Where(x => x.NormalizedName == roleName.ToUpperInvariant())
            .Select(x => x.UserId);

    public Task<IUser?> FindByEmailAsync(string email) => throw new NotSupportedException();

    public Task<IUser?> FindByIdAsync(int userId) => throw new NotSupportedException();

    public Task<Result<IUser>> CreateUserAsync(
        string email,
        string password,
        string firstName = "",
        string lastName = "",
        string? phoneNumber = null,
        int? tenantId = null,
        int? storeId = null
    ) => throw new NotSupportedException();

    public Task<Result> SetUserStoreAsync(IUser user, int? storeId) => throw new NotSupportedException();

    public Task<Result> DeleteUserAsync(int userId) => throw new NotSupportedException();

    public Task<Result> DeleteUserAsync(IUser user) => throw new NotSupportedException();

    public Task<Result> AddToRoleAsync(int userId, string role) => throw new NotSupportedException();

    public Task<Result> AddToRoleAsync(IUser user, string role) => throw new NotSupportedException();

    public Task<IList<string>> GetRolesAsync(int userId) => throw new NotSupportedException();

    public Task<Dictionary<int, IList<string>>> GetRolesForUsersBatchAsync(List<int> userIds) =>
        throw new NotSupportedException();

    public Task<List<int>> GetUserIdsByRoleAsync(string roleName, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<List<int>> GetTenantAdminsAndTargetStoreOfficersAsync(
        int targetStoreId,
        CancellationToken ct = default
    ) => throw new NotSupportedException();

    public Task<bool> RoleExistsAsync(string role) => throw new NotSupportedException();

    public Task<Result> EnsureRoleExistsAsync(string role) => throw new NotSupportedException();

    public Task<Result<IUser>> UpdateUserProfileAsync(
        int userId,
        string firstName,
        string lastName,
        string? phoneNumber,
        string email,
        string? preferredLanguage = null
    ) => throw new NotSupportedException();

    public Task<Result<IUser>> UpdateUserProfileAsync(
        IUser user,
        string firstName,
        string lastName,
        string? phoneNumber,
        string email,
        string? preferredLanguage = null
    ) => throw new NotSupportedException();

    public Task<Result> AdminResetPasswordAsync(IUser user, string newPassword) =>
        throw new NotSupportedException();

    public Task<Result> UpdateUserRoleAsync(IUser user, string newRole) => throw new NotSupportedException();

    public Task<bool> IsLastTenantAdminAsync(int? tenantId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> IsEmailTakenAsync(
        string email,
        int? excludeUserId = null,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();
}

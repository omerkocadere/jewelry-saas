using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultUsers;

/// <summary>Who is assigned to a drawer — what the staff-assignment dialog opens with.</summary>
public sealed record GetVaultUsersQuery(int VaultId) : IQuery<IReadOnlyList<VaultUserDto>>, ITenantScoped;

internal sealed class GetVaultUsersQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetVaultUsersQuery, IReadOnlyList<VaultUserDto>>
{
    public async Task<Result<IReadOnlyList<VaultUserDto>>> Handle(
        GetVaultUsersQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!await context.Vaults.AnyAsync(v => v.Id == request.VaultId, cancellationToken))
            return Result.Failure<IReadOnlyList<VaultUserDto>>(VaultErrors.NotFound(request.VaultId));

        var assignments = await context
            .VaultUsers.AsNoTracking()
            .Where(vu => vu.VaultId == request.VaultId)
            .Select(vu => new { vu.UserId, vu.AssignedAt })
            .ToListAsync(cancellationToken);

        // Two steps rather than a join, and this is the reason: Users carries Identity's soft-delete
        // filter, so joining would silently *drop* a departed colleague's assignment — leaving a
        // drawer that looks unstaffed and an admin who cannot see who to remove. ResolveAsync is the
        // one place WithDeleted() is allowed, and it marks leavers instead of hiding them.
        var names = await context.Users.ResolveAsync(assignments.Select(a => (int?)a.UserId), cancellationToken);

        var rows = assignments
            .Select(a => new VaultUserDto(a.UserId, names.Get(a.UserId).DisplayName, names.Get(a.UserId).IsDeleted, a.AssignedAt))
            // Sorted in memory: SQL cannot order by a name assembled from two nullable columns, and
            // a drawer holds two or three people.
            .OrderBy(u => u.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return Result.Success<IReadOnlyList<VaultUserDto>>(rows);
    }
}

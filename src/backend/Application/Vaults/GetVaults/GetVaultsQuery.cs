using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaults;

/// <summary>Every drawer in the tenant — the admin list, where staff are assigned.</summary>
/// <remarks>
/// Deliberately not narrowed by assignment: this is the screen where assignments are made, and one
/// that hid the unassigned drawers would hide exactly the ones needing attention. The endpoint's own
/// policy is what keeps sellers off it.
/// </remarks>
public sealed record GetVaultsQuery : QueryParamsBase, IQuery<PaginatedList<VaultDto>>, ITenantScoped
{
    public int? StoreId { get; init; }

    /// <summary>Left null the list shows closed drawers too — they are what the filter exists for.</summary>
    public bool? IsActive { get; init; }
}

internal sealed class GetVaultsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetVaultsQuery, PaginatedList<VaultDto>>
{
    public async Task<Result<PaginatedList<VaultDto>>> Handle(
        GetVaultsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Captured and asked per row inside the projection, as VaultAccess does: EF inlines it as a
        // subquery, so the list's "Sil" and the delete itself read one rule.
        var untouched = context.Vaults.Drawers().WithoutHistory(context);

        var page = await context
            .Vaults.AsNoTracking()
            // Drawers only. A bank account stands in no branch and has no staff on it, so every column
            // this screen sorts by is blank for one — and its edit form, which asks a vault which
            // store it is in, could only ever be refused. Accounts are managed on their own screen.
            .Drawers()
            .WhereIf(request.StoreId, v => v.StoreId == request.StoreId!.Value)
            .WhereIf(request.IsActive, v => v.IsActive == request.IsActive!.Value)
            .WhereIf(
                request.SearchTerm,
                v => v.Name.Contains(request.SearchTerm!) || (v.Code != null && v.Code.Contains(request.SearchTerm!))
            )
            .OrderBy(v => v.StoreId)
            .ThenBy(v => v.Name)
            .Select(v => new VaultDto(
                v.Id,
                v.Name,
                v.Code,
                v.Description,
                v.Kind,
                v.StoreId,
                v.Store != null ? v.Store.Name : null,
                v.Currency,
                v.Iban,
                v.IsActive,
                v.IsStoreDefault,
                v.AssignedUsers.Count,
                !v.IsStoreDefault && untouched.Any(u => u.Id == v.Id)
            ))
            .PageByAsync(request, cancellationToken);

        return Result.Success(page);
    }
}

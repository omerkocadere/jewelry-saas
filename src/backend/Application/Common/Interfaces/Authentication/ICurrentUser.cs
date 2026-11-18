namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Represents the currently authenticated user.
/// </summary>
public interface ICurrentUser
{
    int? UserId { get; }
    string? UserName { get; }
    string? Email { get; }
    string? FirstName { get; }
    string? LastName { get; }
    string? PhoneNumber { get; }

    IEnumerable<string> Roles { get; }
    bool IsAuthenticated { get; }
    bool IsTenantAdmin { get; }
    bool IsSuperAdmin { get; }
    bool IsStoreStaff { get; }
    bool IsStockOfficer { get; }
    bool IsAnyAdmin => IsTenantAdmin || IsSuperAdmin;

    /// <summary>
    /// The roles behind <c>CanManageStorePolicy</c>, for a handler whose endpoint admits the counter
    /// but whose request carries a part the counter may not do — a supervised correction among
    /// ordinary collections. Mirrors <c>SessionStore.canManageStore</c> name for name.
    /// </summary>
    bool CanManageStore => IsTenantAdmin || IsStockOfficer;

    // ── What a role may see of the tenant's money ───────────────────────────────
    //
    // Named rules rather than a role test at each site, because "is this person an admin" is not the
    // question and answering it is how both of these went wrong. A field that says what the tenant paid
    // or made goes behind one of these two, and choosing between them is the whole of the decision.
    //
    // Scope ("which store, which drawer") and authority ("may overrule someone else's transfer") stay
    // on IsAnyAdmin: there the question really is whether the person is an admin.

    /// <summary>
    /// What a piece cost: its workmanship, its margin, its fixed cost, and the has figures derived
    /// from them.
    /// </summary>
    /// <remarks>
    /// <b>Wider than the admins, and it has to be.</b> A stock officer types the workmanship and the
    /// margin in when they add a piece, and the edit form loads what it will save — gating this on
    /// <see cref="IsAnyAdmin"/> hid nothing from them and silently wiped both fields on their next
    /// save. The seller at the counter is the one who never sees them; what they negotiate with is the
    /// tenant's stated latitude.
    /// </remarks>
    bool CanSeeProductCost => IsAnyAdmin || IsStockOfficer;

    /// <summary>
    /// What the tenant made: a fiş's profit columns, a drawer's cost basis, the profit report.
    /// </summary>
    /// <remarks>
    /// Narrower than <see cref="CanSeeProductCost"/> on purpose. Knowing what a piece cost is part of
    /// putting it on the shelf; knowing what the tenant earned on it is not part of any job but the
    /// owner's.
    /// </remarks>
    bool CanSeeEarnings => IsAnyAdmin;

    /// <summary>Full display name, trimmed. Empty string if both names are absent.</summary>
    string FullName => $"{FirstName} {LastName}".Trim();

    /// <summary>
    /// The tenant ID the user belongs to.
    /// Null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    int? TenantId { get; }

    /// <summary>
    /// The store this user is bound to.
    /// Only set for StoreStaff and StockOfficer roles. Null for TenantAdmin and SuperAdmin.
    /// </summary>
    int? StoreId { get; }

    /// <summary>
    /// The impersonator's user ID if this is an impersonated session; otherwise null.
    /// Set via impersonator_id claim embedded during impersonation cookie swap.
    /// </summary>
    int? ImpersonatorId { get; }
}

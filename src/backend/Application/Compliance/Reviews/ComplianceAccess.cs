using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews;

/// <summary>Who may read a review: the shop's owner in their own session — never a SuperAdmin wearing the owner's account.</summary>
/// <remarks>The endpoint already admits TenantAdmins only. An impersonated session is an owner's account in someone
/// else's hands; a review can lead to a suspicious-transaction report, whose existence may be told to nobody
/// (5549 md. 4/2, Tedbirler md. 29).</remarks>
internal static class ComplianceAccess
{
    public static Error? Refusal(ICurrentUser user) =>
        user.ImpersonatorId is not null ? ComplianceErrors.NotWhileImpersonating : null;
}

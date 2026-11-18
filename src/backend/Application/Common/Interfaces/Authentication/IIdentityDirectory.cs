namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>The few facts about accounts that a tenant's request needs from outside its tenant.</summary>
/// <remarks>
/// <para><b>The way out of the tenant to its accounts.</b> A tenant's request reads its own tenant's rows and nothing
/// else, so what an account outside it knows has to be asked here: whether an e-mail is free across every tenant, and
/// the name of the SuperAdmin behind an impersonation. Each answer is read in a platform scope of its own and comes
/// back as the fact alone, a yes or a name, never a row the request could go on to read or change. The one other
/// platform lookup a tenant's request makes is the exchange-rate snapshot's load, platform rates the request cannot
/// steer (spec §8.6); it reaches another tenant's scope only through <c>InTenantAsync</c>, from a source
/// <c>TenancyArchitectureTests.TenantScopeOpeners</c> lists.</para>
///
/// <para><b>The list is a decision.</b> A test pins these methods, so a new way out of the tenant is added on purpose
/// or not at all.</para>
/// </remarks>
public interface IIdentityDirectory
{
    /// <summary>Whether an account, in any tenant or none and deleted or not, already holds this e-mail.</summary>
    /// <param name="exceptUserId">An account whose own e-mail it may be: the one being edited.</param>
    /// <remarks>
    /// A deleted account keeps its e-mail, so whoever took it next would sign in where the leaver did. The e-mail is
    /// an account's user name too, so this is the user-name check under the name a form asks it by.
    /// </remarks>
    Task<bool> IsEmailTakenAsync(string email, int? exceptUserId, CancellationToken ct);

    /// <summary>Whether an account, in any tenant or none and deleted or not, already signs in with this user name.</summary>
    /// <param name="exceptUserId">An account whose own user name it may be: the one being edited.</param>
    Task<bool> IsUserNameTakenAsync(string userName, int? exceptUserId, CancellationToken ct);

    /// <summary>The display name of a platform account (one with no tenant), or <c>null</c> for any other id.</summary>
    /// <remarks>The impersonation banner's question: the SuperAdmin acting as a tenant's user is no row of that tenant.</remarks>
    Task<string?> GetPlatformUserDisplayNameAsync(int userId, CancellationToken ct);
}

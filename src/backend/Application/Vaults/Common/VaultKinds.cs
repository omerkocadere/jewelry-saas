using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Which kinds of vault a read is about, said out loud.
/// </summary>
/// <remarks>
/// <para><b>A bank account is a <see cref="Vault"/>, and it is not a kasa.</b> The first half is
/// load-bearing: <c>VaultAssetPosition</c> is keyed by valuable with no vault in the key, so money
/// costs the shop the same wherever it is kept, and an account being a vault is what puts card and
/// havale money into that one pool. The second half is what the counter sees — a çekmece is opened
/// and counted, an account is read off a statement — and it is why no screen may offer one where the
/// other belongs.</para>
///
/// <para><b>The split used to live at every call site, which means it lived nowhere.</b> Three reads
/// forgot it and none of them failed: <c>GetVaults</c> put accounts on the drawer-management screen,
/// whose edit form then asked an account which branch it stands in; <c>GetVaultOptions</c> was titled
/// "every open drawer" while returning accounts too; and the collection dialog sorted the two apart in
/// the browser, where a rule about who may be named does not belong.</para>
///
/// <para><b><see cref="OfAnyKind"/> filters nothing, and that is the whole point.</b> A read that
/// genuinely serves both — a name lookup, a transfer picker, the settlement accounts a fiş may
/// name — says so in a word, so that "both" is a sentence somebody wrote rather than what happens
/// when they write nothing. <c>VaultKindSeamTests</c> holds every set-returning read to it; naming
/// one vault by id is exempt, because a read asking for <i>that</i> vault has no kind to be wrong
/// about.</para>
///
/// <para>Sits beside <see cref="VaultAccess.Accessible"/> because it is the same shape of thing: a
/// narrowing that belongs on the query rather than in the caller's memory. The two compose, and the
/// order does not matter — one asks whose, the other asks which.</para>
/// </remarks>
public static class VaultKinds
{
    /// <summary>The çekmeceler: what a person opens, counts and stands behind.</summary>
    public static IQueryable<Vault> Drawers(this IQueryable<Vault> vaults) =>
        vaults.Where(v => v.Kind == VaultKind.Drawer);

    /// <summary>The shop's bank accounts: what a statement is read against.</summary>
    public static IQueryable<Vault> BankAccounts(this IQueryable<Vault> vaults) =>
        vaults.Where(v => v.Kind == VaultKind.Bank);

    /// <summary>
    /// Both, deliberately. <b>Returns the query untouched</b> — see the type's own note: this exists to
    /// be written, not to filter.
    /// </summary>
    public static IQueryable<Vault> OfAnyKind(this IQueryable<Vault> vaults) => vaults;
}

using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.BankAccounts.Common;

/// <summary>One of the tenant's bank accounts, as SQL hands it over.</summary>
/// <remarks>
/// Read apart from its balances rather than joined in the query: an account with no balance row still
/// has a line to print, and that line's currency can only come from here.
/// </remarks>
/// <param name="Currency">
/// The one money this account holds — <see cref="Vault.Holds"/> refuses any other. Non-null: the
/// column is nullable because a drawer has none, but <see cref="Vault.OpenBankAccount"/> is the only
/// way to make a bank account and it always sets one. The narrowing is asserted once, in the
/// projection that has already filtered to bank accounts, rather than defended on every read.
/// </param>
public sealed record BankAccountRow(int VaultId, string Name, SettlementUnit Currency);

/// <summary>What each of the tenant's accounts holds.</summary>
/// <remarks>
/// <para>Two screens ask this — Varlıklarım prints it beside the drawers' cash, Banka Hesapları prints
/// it beside the IBAN — and they must not answer differently. The shaping differs and the rule does
/// not, so the rule lives here and each caller builds its own row from the answer.</para>
///
/// <para>Pure, and tested through <c>AssetFoldTests</c>: no database is needed to prove that an
/// account nothing has reached still has a line, or that two currencies stay two rows.</para>
/// </remarks>
public static class BankAccountHoldings
{
    /// <summary>
    /// Every account, with what stands in it — <b>including the ones holding nothing</b>.
    /// </summary>
    /// <remarks>
    /// <para><b>Nought keeps its row.</b> "Nothing landed here" is the answer somebody holding a
    /// statement came to check, and an account missing from a list of the tenant's accounts reads as an
    /// account the tenant does not have. That is the one rule this does not share with a drawer's cash,
    /// which drops its zeroes — a çekmece is on screen either way.</para>
    ///
    /// <para><b>The currency comes from the account, not from its rows.</b> An account with no rows has
    /// no other source for one, and by <see cref="Vault.Holds"/> it is the account's own money anyway.</para>
    ///
    /// <para>Ordered currency first, so a tenant with lira and dollar accounts reads them in blocks
    /// rather than interleaved by name.</para>
    /// </remarks>
    public static List<(BankAccountRow Account, SettlementUnit Currency, decimal Amount)> Of(
        IReadOnlyCollection<BankAccountRow> accounts,
        IReadOnlyCollection<VaultBalanceRow> balances
    ) =>
        [
            .. accounts
                .Select(account =>
                    (
                        Account: account,
                        Currency: account.Currency,
                        Amount: balances
                            .Where(b =>
                                b.VaultId == account.VaultId
                                && b.Asset.Kind == ValuableKind.Cash
                                && b.Asset.Currency == account.Currency
                            )
                            .Sum(b => b.Quantity)
                    )
                )
                .OrderBy(r => r.Currency)
                .ThenBy(r => r.Account.Name, StringComparer.CurrentCulture),
        ];
}

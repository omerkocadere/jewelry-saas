using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.BankAccounts.Common;

/// <summary>One of the shop's bank accounts, as SQL hands it over.</summary>
/// <remarks>
/// Read apart from its balances rather than joined in the query: an account with no balance row still
/// has a line to print, and that line's currency can only come from here.
/// </remarks>
/// <param name="Currency">
/// The one money this account holds — <see cref="Vault.Holds"/> refuses any other. Nullable only
/// because the column is: a drawer has none, and the type is shared.
/// </param>
public sealed record BankAccountRow(int VaultId, string Name, SettlementUnit? Currency);

/// <summary>What each of the shop's accounts holds.</summary>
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
    /// statement came to check, and an account missing from a list of the shop's accounts reads as an
    /// account the shop does not have. That is the one rule this does not share with a drawer's cash,
    /// which drops its zeroes — a çekmece is on screen either way.</para>
    ///
    /// <para><b>The currency comes from the account, not from its rows.</b> An account with no rows has
    /// no other source for one, and by <see cref="Vault.Holds"/> it is the account's own money anyway.
    /// The fall-through to a row's currency covers only an account whose column was never filled: it
    /// keeps real money on screen rather than dropping the line, and an account with neither has
    /// nothing to print because it has nothing at all.</para>
    ///
    /// <para>Ordered currency first, so a shop with lira and dollar accounts reads them in blocks
    /// rather than interleaved by name.</para>
    /// </remarks>
    public static List<(BankAccountRow Account, SettlementUnit Currency, decimal Amount)> Of(
        IReadOnlyCollection<BankAccountRow> accounts,
        IReadOnlyCollection<VaultBalance> balances
    )
    {
        List<(BankAccountRow Account, SettlementUnit Currency, decimal Amount)> rows = [];

        foreach (var account in accounts)
        {
            var held = balances.Where(b => b.VaultId == account.VaultId && b.Asset.Kind == ValuableKind.Cash);
            var currency = account.Currency ?? held.FirstOrDefault()?.Asset.Currency;

            if (currency is null)
            {
                continue;
            }

            rows.Add((account, currency.Value, held.Where(b => b.Asset.Currency == currency).Sum(b => b.Quantity)));
        }

        return [.. rows.OrderBy(r => r.Currency).ThenBy(r => r.Account.Name, StringComparer.CurrentCulture)];
    }
}

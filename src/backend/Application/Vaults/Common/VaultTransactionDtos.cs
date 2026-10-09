using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Where a transaction leads, when it leads anywhere.</summary>
/// <remarks>
/// <b>Not <see cref="VaultSourceKind"/>, and confusing the two is the bug this exists to prevent.</b>
/// The source kind says what <i>wrote</i> the transaction; this says what a reader can <i>open</i>.
/// They part company on a collection: the source is a <c>CurrentAccountEntry</c> and the thing worth
/// opening is the customer's statement — a different id entirely. One enum for both is how a row ends
/// up pointing at <c>/customers/418/statement</c> with a ledger-entry id in it.
/// </remarks>
public enum VaultTransactionLinkTarget
{
    SaleDocument = 1,
    VaultTransfer = 2,
    CounterpartyStatement = 3,

    /// <summary>A stock purchase — goods taken in by weight from a workshop or a wholesaler.</summary>
    StockPurchase = 4,
}

/// <summary>The one place a transaction can send its reader.</summary>
/// <param name="Id">
/// The id to open — <b>never</b> the transaction's <c>SourceId</c> as such. See
/// <see cref="VaultTransactionLinkTarget"/>.
/// </param>
/// <param name="Label">
/// What the reader sees beside the number: the drawer at the other end of a transfer, the customer's
/// name. "Transfer · Depo" answers where it went; "T418" alone does not. <c>null</c> for a fiş, whose
/// number is the row's own and would only say the same thing twice.
/// </param>
public sealed record VaultTransactionLinkDto(VaultTransactionLinkTarget Target, int Id, string? Label);

/// <summary>
/// One transaction on a drawer's ledger — a fiş, a transfer, a cari entry or a movement typed in by
/// hand — with every leg it is made of.
/// </summary>
/// <remarks>
/// <para><b>The transaction is the row, not the movement.</b> A fiş that moved three valuables through
/// this drawer is one block with one number and one profit; listed as three loose movements, a reader
/// had to match them up by time and the fiş's profit had nowhere to sit. The history pages, sorts and
/// filters these, so a block is never split across two pages.</para>
///
/// <para><b>A fiş is shown whole</b> — the piece off the shelf, what left and arrived here, the card
/// that settled at the bank and the debt left on the account — because its profit is the difference of
/// all of them, not of the part that touched this drawer. A leg that did not touch this drawer carries
/// the place it did touch (<see cref="LegDto.VaultId"/>; none for the shelf and the account).</para>
///
/// <para><b>What a seller may not read is withheld by <c>EarningsConfidentiality</c></b>:
/// <see cref="Profits"/>, <see cref="IsProfitUncomputed"/> and each leg's has value — the profit is
/// nothing but the difference of those.</para>
/// </remarks>
/// <param name="Id">
/// The drawer's transaction header — one per source on this drawer, so unique across the list and
/// stable across reads. The same fiş has another id on the bank account its card settled into.
/// </param>
/// <param name="VaultId">
/// The drawer whose ledger this block is a part of — and the one its <see cref="BalancesAfter"/> are
/// of. On one drawer's history it is the same on every row; on the history of several it is what tells
/// the rows apart: a transfer is two blocks, one in each drawer's ledger, with the same number.
/// </param>
/// <param name="VaultName">That drawer's name, for the column that says which one.</param>
/// <param name="SourceKind">What wrote it; <see cref="VaultSourceKind.Manual"/> for a hand-typed movement.</param>
/// <param name="SourceId">The source's id; <c>null</c> for a hand-typed movement, which has no source.</param>
/// <param name="Number">The "Hareket No" — see <c>TransactionNumber</c>.</param>
/// <param name="OccurredAt">
/// When the transaction began on this drawer — its first movement here, or the fiş's own time for one
/// that moved nothing here. A cancellation writes later movements, and the block stays where the sale
/// happened.
/// </param>
/// <param name="IsCancelled">
/// A cancelled fiş, a transfer sent back to where it came from, or a hand-typed entry taken back — the
/// last one can be cancelled from this list itself (<c>CancelVaultEntryCommand</c>).
/// </param>
/// <param name="Kind">The fiş's register — gold, silver or fixed-cost; <c>null</c> for anything but a fiş.</param>
/// <param name="Profits">
/// What the fiş earned, one row per unit. <c>null</c> for anything but a fiş, which earns nothing; empty
/// on a fiş that could not be computed, and for any reader who may not see earnings.
/// </param>
/// <param name="IsProfitUncomputed">
/// <c>true</c> when a leg of the fiş could not be valued; <c>null</c> for anything but a fiş and for a
/// reader who may not know either way.
/// </param>
/// <param name="Link">Where the reader can go, or <c>null</c> when there is nowhere — a hand-typed row.</param>
/// <param name="Legs">
/// Everything the transaction is made of, in the order it reads: a fiş's items, tenders and residual;
/// otherwise this drawer's own movements, oldest first.
/// </param>
/// <param name="BalancesAfter">
/// What this drawer held of each valuable the transaction moved here — the "bakiye". A transfer, a cari
/// entry or a hand-typed row carries one per movement, found by the leg's id, so a cancellation reads
/// line by line: the debit, then the return. A fiş carries one per valuable, right after the fiş, found
/// by the valuable. A leg that did not touch this drawer finds none.
/// </param>
public sealed record VaultTransactionDto(
    int Id,
    int VaultId,
    string VaultName,
    VaultSourceKind SourceKind,
    string Number,
    DateTimeOffset OccurredAt,
    bool IsCancelled,
    SaleKind? Kind,
    IReadOnlyList<ProfitAmountDto>? Profits,
    bool? IsProfitUncomputed,
    VaultTransactionLinkDto? Link,
    IReadOnlyList<LegDto> Legs,
    IReadOnlyList<VaultBalanceAfterDto> BalancesAfter
);

/// <summary>What a drawer held of one valuable, immediately after a movement or a transaction moved it.</summary>
/// <param name="LegId">
/// The leg this is the balance after — a movement's own leg. <c>null</c> for a fiş, whose legs are read
/// from its document and so are matched by <paramref name="Asset"/>.
/// </param>
public sealed record VaultBalanceAfterDto(ValuableRefDto Asset, decimal Quantity, string? LegId);

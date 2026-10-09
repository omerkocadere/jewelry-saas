using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>One movement, as the "Cari Hareketler" tab lists it.</summary>
/// <param name="Number">
/// The "Hareket No" — the number the drawer screen prints for the same movement, so one figure finds it
/// on both: the printed number of the fiş it came from, a mal alış's number, or <c>C</c> and the entry's
/// own id for one typed in at the counter (a collection, a correction, an opening balance).
/// </param>
/// <param name="Amount">
/// Signed as stored — positive increases what the customer owes. The statement splits it into borç
/// and alacak columns; a movement list does not, because a running list reads better with one column
/// and a sign.
/// </param>
/// <param name="BalanceAfter">
/// Where this unit's account stood right after the movement, signed like <paramref name="Amount"/> — the
/// "Bakiye" a ledger sheet prints beside the amount. Over the whole account, not the page, so it reads
/// the same whatever the page, the filter or the sort.
/// </param>
/// <param name="VaultName">
/// The drawer or bank account the money went through — or, for a fiş's veresiye, the drawer the fiş
/// was rung up at. The shop's own list, not the statement: the customer is handed the statement and
/// has no use for which çekmece took their money, while the shop reconciling a count has every use for
/// it. Closed and deleted vaults still name themselves.
/// </param>
/// <param name="Invoice">
/// On the entry a fiş itself left here — its veresiye — the fiş's invoice: whether it has one, and whether this
/// reader may issue it. Null on every other entry, and on a fiş with neither an invoice nor one to issue.
/// </param>
public sealed record CurrentAccountEntryDto(
    int Id,
    string Number,
    DateTimeOffset OccurredAt,
    SettlementUnit Unit,
    decimal Amount,
    decimal BalanceAfter,
    CurrentAccountEntryType EntryType,
    CurrentAccountSourceKind SourceKind,
    int? SourceId,
    string? Description,
    string ActorFullName,
    int? VaultId,
    string? VaultName,
    SaleInvoiceBadgeDto? Invoice
);

/// <summary>One line of an account statement, in the columns a Turkish ledger prints.</summary>
public sealed record StatementLineDto(
    DateTimeOffset OccurredAt,
    CurrentAccountEntryType EntryType,
    string? Description,
    string ActorFullName,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance
);

/// <summary>An account statement (cari ekstre) for one unit over one period.</summary>
/// <param name="OpeningBalance">Devir — where the account stood before the first line.</param>
/// <remarks>
/// <c>OpeningBalance + TotalDebit − TotalCredit = ClosingBalance</c>. That line is what lets the
/// customer check the page by hand, which is what the page is for.
/// </remarks>
public sealed record CurrentAccountStatementDto(
    int CounterpartyId,
    string CounterpartyFullName,
    SettlementUnit Unit,
    DateTimeOffset From,
    DateTimeOffset To,
    decimal OpeningBalance,
    IReadOnlyList<StatementLineDto> Lines,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance
);

/// <summary>Outstanding debt split by how long it has been outstanding.</summary>
public sealed record AgingBucketsDto(decimal UpTo30, decimal Days31To60, decimal Days61To90, decimal Over90);

/// <summary>One row of the tenant-wide "who owes me" list.</summary>
/// <param name="Aging">
/// For <c>AgedUnit</c> only. Ageing is per unit because grams and lira share no scale — adding them
/// would produce a number in no unit at all.
/// </param>
/// <param name="IsOverLimit">
/// The customer has passed the risk limit the shop set for them. A flag, not a block: the jeweler
/// standing at the counter knows things the limit does not.
/// </param>
public sealed record CounterpartyBalanceRowDto(
    int CounterpartyId,
    string CounterpartyFullName,
    CounterpartyRole Role,
    string? PhoneNumber,
    IReadOnlyList<CurrentAccountBalanceDto> Balances,
    SettlementUnit AgedUnit,
    AgingBucketsDto Aging,
    decimal? CreditLimit,
    SettlementUnit? CreditLimitUnit,
    bool IsOverLimit,
    DateTimeOffset? LastMovementAt
);

/// <summary>What the balance list adds up to in one register.</summary>
/// <param name="Receivable">What the listed cards owe the shop, as a positive figure.</param>
/// <param name="Payable">What the shop owes the listed cards, as a positive figure.</param>
/// <remarks>
/// Two figures and never their difference: who to call and whom to pay are separate errands, and a
/// net of the two answers neither.
/// </remarks>
public sealed record CurrentAccountBalanceTotalDto(SettlementUnit Unit, decimal Receivable, decimal Payable);

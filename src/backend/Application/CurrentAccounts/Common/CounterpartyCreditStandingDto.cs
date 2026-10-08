using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>One customer's risk position: the limit and every open balance, read together.</summary>
/// <param name="Balances">
/// Only the non-zero ones, like the customer list — a settled register says nothing about risk.
/// </param>
/// <remarks>
/// The comparison itself stays with the caller: the limit is a flag, not a block (see
/// <see cref="Domain.CurrentAccounts.CurrentAccount.CreditLimit"/>), and only the caller knows the
/// balance the fiş <i>would</i> produce.
/// </remarks>
public sealed record CounterpartyCreditStandingDto(
    decimal? CreditLimit,
    SettlementUnit? CreditLimitUnit,
    IReadOnlyList<CurrentAccountBalanceDto> Balances
);

using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.BankAccounts.Common;

/// <summary>One of the tenant's bank accounts, as the transfer picker and the settings list show it.</summary>
/// <param name="IsActive">
/// False for a closed account. Returned rather than filtered away — a fiş written while it was open
/// still has to name it, and the picker is what hides it.
/// </param>
public sealed record BankAccountDto(int Id, string Name, string? Iban, SettlementUnit Currency, bool IsActive);

/// <summary>One account, with what stands in it — the Banka Hesapları screen's row.</summary>
/// <remarks>
/// A <see cref="BankAccountDto"/> plus the one figure that one deliberately withholds. Its own record
/// rather than a nullable field on that one: which fields a payload carries is how a reader tells the
/// picker apart from the report, and a nullable balance would make "may I see it" and "is there any"
/// the same question.
/// </remarks>
/// <param name="Amount">
/// Nought is a real answer and keeps its row — see <see cref="BankAccountHoldings.Of"/>.
/// </param>
public sealed record BankAccountBalanceDto(
    int Id,
    string Name,
    string? Iban,
    SettlementUnit Currency,
    bool IsActive,
    decimal Amount
);

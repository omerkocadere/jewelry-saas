using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.BankAccounts.Common;

/// <summary>One of the shop's bank accounts, as the transfer picker and the settings list show it.</summary>
/// <param name="IsActive">
/// False for a closed account. Returned rather than filtered away — a fiş written while it was open
/// still has to name it, and the picker is what hides it.
/// </param>
public sealed record BankAccountDto(int Id, string Name, string? Iban, SettlementUnit Currency, bool IsActive);

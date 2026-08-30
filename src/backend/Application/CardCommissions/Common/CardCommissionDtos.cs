namespace KuyumSmart.Application.CardCommissions.Common;

/// <summary>One instalment run on one terminal, and what the bank takes for it.</summary>
/// <param name="Rate">
/// Percentage of the charged amount. Zero is a real answer, not "unset" — an interest-free single
/// charge is a thing banks sell, and the absence of the row is what means "not told".
/// </param>
public sealed record CardCommissionRowDto(int Instalments, decimal Rate);

/// <summary>One terminal's whole sheet.</summary>
/// <param name="Rows">
/// Ascending by instalment count. Empty for an account the shop has not configured yet — the block
/// is still returned, so the screen shows every terminal rather than only the ones already filled
/// in, and the counter can tell "no sheet" from "no such account".
/// </param>
public sealed record BankCardCommissionsDto(
    int BankAccountId,
    string BankAccountName,
    IReadOnlyList<CardCommissionRowDto> Rows
);

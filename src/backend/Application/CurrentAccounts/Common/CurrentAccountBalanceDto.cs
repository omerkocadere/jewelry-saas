using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>A customer's position in one settlement unit.</summary>
/// <param name="Balance">
/// Signed: positive means the customer owes us. The client decides how to say that — "borçlu" in
/// red, "alacaklı" in green — because only the client knows the space it has.
/// </param>
/// <remarks>
/// Balances are reported per unit and never netted: 15,000 TL and 12.4 g of has are one customer's
/// position, and adding them would produce a number in no unit at all.
/// </remarks>
public sealed record CurrentAccountBalanceDto(SettlementUnit Unit, decimal Balance);

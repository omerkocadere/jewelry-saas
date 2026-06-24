namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>
/// Snapshot of a tenant's AI Studio credit wallet.
/// </summary>
/// <param name="TotalCredits">Sum of remaining credits across all usable (active, unexpired) lots.</param>
/// <param name="Lots">All usable lots ordered by nearest expiry first; empty when the wallet has no credits.</param>
public sealed record CreditBalanceDto(int TotalCredits, IReadOnlyList<CreditLotSummaryDto> Lots);

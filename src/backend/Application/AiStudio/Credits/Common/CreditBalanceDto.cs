namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>
/// Snapshot of a tenant's AI Studio credit wallet.
/// </summary>
/// <param name="TotalCredits">Sum of remaining credits across all usable (active, unexpired) lots. Can be
/// fractional (e.g. 48.5) after a premium spend.</param>
/// <param name="Lots">All usable lots ordered by nearest expiry first; empty when the wallet has no credits.</param>
public sealed record CreditBalanceDto(decimal TotalCredits, IReadOnlyList<CreditLotSummaryDto> Lots);

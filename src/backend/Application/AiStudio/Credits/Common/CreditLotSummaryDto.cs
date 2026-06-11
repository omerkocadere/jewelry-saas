namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>A single active credit lot entry in the wallet balance breakdown.</summary>
/// <param name="RemainingCredits">Credits remaining in this lot.</param>
/// <param name="ExpiresAt">When this lot expires.</param>
public sealed record CreditLotSummaryDto(int RemainingCredits, DateTimeOffset ExpiresAt);

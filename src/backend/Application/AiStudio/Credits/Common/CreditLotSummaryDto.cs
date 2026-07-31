namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>A single active credit lot entry in the wallet balance breakdown.</summary>
/// <param name="RemainingCredits">Credits remaining in this lot (fractional after a premium spend).</param>
/// <param name="ExpiresAt">When this lot expires.</param>
public sealed record CreditLotSummaryDto(decimal RemainingCredits, DateTimeOffset ExpiresAt);

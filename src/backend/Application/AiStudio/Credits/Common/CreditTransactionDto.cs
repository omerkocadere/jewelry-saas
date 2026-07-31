using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>A single credit wallet ledger entry, for the movement history view.</summary>
/// <param name="Amount">Signed credit delta: positive for grants, negative for consumption/expiry. Fractional
/// for a premium spend (e.g. -1.5).</param>
public sealed record CreditTransactionDto(
    int Id,
    int? LotId,
    CreditTransactionType Type,
    decimal Amount,
    string? Reference,
    string? Description,
    DateTimeOffset Created
);

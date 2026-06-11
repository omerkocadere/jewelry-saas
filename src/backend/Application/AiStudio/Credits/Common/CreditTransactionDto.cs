using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.Common;

/// <summary>A single credit wallet ledger entry, for the movement history view.</summary>
public sealed record CreditTransactionDto(
    int Id,
    int? LotId,
    CreditTransactionType Type,
    int Amount,
    string? Reference,
    string? Description,
    DateTimeOffset Created
);

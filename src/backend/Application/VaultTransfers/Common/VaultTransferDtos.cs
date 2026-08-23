using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>One valuable on a transfer.</summary>
/// <param name="PureGoldGrams">
/// The fine gold on this line, recomputed from the catalog on every read like every other has figure —
/// never stored. A silver or cash line is zero.
/// </param>
public sealed record VaultTransferItemDto(ValuableRefDto Asset, decimal Quantity, decimal PureGoldGrams);

/// <summary>A transfer as the list and the detail screen show it.</summary>
/// <param name="ItemCount">
/// Sent alongside <see cref="Items"/> so the list can render "3 kalem" without paging every line in.
/// </param>
/// <param name="InitiatedByUserId">
/// Exposed beside the name so the client compares ids rather than full-name strings when deciding
/// whether to offer "cancel" or "approve" — two sellers can share a name, and one of them would then
/// be shown a button that 403s.
/// </param>
public sealed record VaultTransferDto(
    int Id,
    VaultTransferStatus Status,
    int SourceVaultId,
    string SourceVaultName,
    int TargetVaultId,
    string TargetVaultName,
    string? Description,
    DateTimeOffset OccurredAt,
    DateTimeOffset Created,
    int? InitiatedByUserId,
    UserDisplay InitiatedBy,
    int? ReviewedByUserId,
    UserDisplay? ReviewedBy,
    DateTimeOffset? ReviewedAt,
    string? ReviewNote,
    int ItemCount,
    decimal TotalPureGoldGrams,
    IReadOnlyList<VaultTransferItemDto> Items
);

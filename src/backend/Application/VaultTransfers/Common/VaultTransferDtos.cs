using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>One valuable on a transfer.</summary>
/// <param name="PureGold">
/// This line's share of <see cref="VaultTransferDto.TotalPureGold"/>, valued the same way — so the list
/// can write it beside the quantity it belongs to. Nought for a line the total does not count (cash,
/// silver). Every figure prints at two decimals, so lines can sit 0,01 off the printed total.
/// </param>
public sealed record VaultTransferItemDto(ValuableRefDto Asset, decimal Quantity, decimal PureGold);

/// <summary>A transfer as the list and the detail screen show it.</summary>
/// <param name="ItemCount">
/// Sent alongside <see cref="Items"/> so the list can render "3 kalem" without paging every line in.
/// </param>
/// <param name="InitiatedByUserId">
/// Exposed beside the name so the client compares ids rather than full-name strings when deciding
/// whether to offer "cancel" or "approve" — two sellers can share a name, and one of them would then
/// be shown a button that 403s.
/// </param>
/// <param name="TotalPureGold">
/// The has altın of the gold the transfer moves — sarrafiye, hurda and külçe — valued exactly as the
/// Kasa card values the same goods: a coin at the shop's has çarpanı, hurda at its has milyemi, a bar at
/// its hallmark. So the figure is what the sending drawer's has total loses and the receiving one's
/// gains for those lines, never a second "has" for the same goods.
/// <para>Cash and silver stay out, as they always did here. The Kasa turns cash into has at the live
/// rate; a transfer is a record of what moved, and a total that drifted with the rate every time the
/// screen was opened would not be one. Recomputed on every read, never stored, so a changed çarpan
/// reaches it the same moment it reaches the Kasa.</para>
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
    decimal TotalPureGold,
    IReadOnlyList<VaultTransferItemDto> Items
);

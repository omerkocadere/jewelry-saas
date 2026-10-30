using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>One valuable on a transfer.</summary>
public sealed record VaultTransferItemDto(ValuableRefDto Asset, decimal Quantity);

/// <summary>A transfer as the list and the detail screen show it.</summary>
/// <param name="ItemCount">
/// Sent alongside <see cref="Items"/> so the list can render "3 kalem" without paging every line in.
/// </param>
/// <param name="InitiatedByUserId">
/// Who started it, by id beside the name: two sellers can share a name. Not for deciding which buttons
/// to offer — <paramref name="CanReview"/> and <paramref name="CanCancel"/> say that.
/// </param>
/// <param name="CanReview">
/// This reader may accept or refuse it now: it is still pending, they work the receiving drawer (or are an
/// admin), and they did not start it themselves — an admin may accept their own. The answer
/// <c>ReviewVaultTransferCommand</c> would give, by its own rule (<see cref="VaultTransferAccess"/>).
/// </param>
/// <param name="CanCancel">
/// This reader may take it back now: it is still pending, and they started it or are an admin. The answer
/// <c>CancelVaultTransferCommand</c> would give, by its own rule.
/// </param>
/// <param name="TotalPureGold">
/// The has altın of the gold the transfer moves — sarrafiye, hurda and külçe — valued exactly as the
/// Kasa card values the same goods: a coin at the tenant's has çarpanı, hurda at its has milyemi, a bar at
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
    bool CanReview,
    bool CanCancel,
    int ItemCount,
    decimal TotalPureGold,
    IReadOnlyList<VaultTransferItemDto> Items
);

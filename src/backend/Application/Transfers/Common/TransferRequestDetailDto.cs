using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestItemDto(
    int ProductId,
    string ProductCode,
    string? ProductName,
    // Gross (scale) weight in grams, snapshotted on the item at request time — it survives later
    // product edits or deletion. Null only when the product was FixedCost-priced (no weight to capture).
    decimal? GrossWeight,
    string? ThumbnailUrl,
    string? PreviewUrl
);

public record TransferRequestDetailDto(
    int Id,
    TransferRequestStatus Status,
    int SourceStoreId,
    string SourceStoreName,
    int TargetStoreId,
    string TargetStoreName,
    int ItemsCount,
    string? Description,
    UserDisplay RequestedBy,
    // The requester's user ID (sourced from CreatedBy). Exposed alongside the display name so the
    // frontend compares IDs — not fragile full-name strings — to determine cancel/review eligibility.
    int RequestedByUserId,
    DateTimeOffset Created,
    DateTimeOffset? ReviewedAt,
    int? ReviewedByUserId,
    // Null when nobody has reviewed the transfer yet.
    UserDisplay? ReviewedBy,
    string? ReviewNote,
    IReadOnlyList<TransferRequestItemDto> Items
);

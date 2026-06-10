using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestItemDto(
    int ProductId,
    string ProductCode,
    string? ProductName,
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
    string RequestedByFullName,
    // The requester's user ID (sourced from CreatedBy). Exposed alongside the display name so the
    // frontend compares IDs — not fragile full-name strings — to determine cancel/review eligibility.
    int RequestedByUserId,
    DateTimeOffset Created,
    DateTimeOffset? ReviewedAt,
    string? ReviewedByFullName,
    string? ReviewNote,
    IReadOnlyList<TransferRequestItemDto> Items
);

using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestSummaryDto(
    int Id,
    TransferRequestStatus Status,
    string SourceStoreName,
    string TargetStoreName,
    int ItemsCount,
    // Sum of the items' snapshotted gross weights (grams), taken at request time. Because the
    // weight is snapshotted on each item, the total stays correct even after a product is edited
    // or soft-deleted. Items whose snapshot is null (FixedCost products with no weight) contribute 0.
    decimal TotalGrossWeight,
    string RequestedByFullName,
    DateTimeOffset Created,
    string? ReviewedByFullName
);

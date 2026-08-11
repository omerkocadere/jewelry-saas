using KuyumSmart.Application.Common.UserNames;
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
    // The requester's ID. TransferRequest has no dedicated column — the audit interceptor stamps
    // CreatedBy with the authenticated user, who is always the requester (see the entity's comment).
    // Projected from SQL; the name below is resolved afterwards against Users.
    int? RequestedByUserId,
    UserDisplay RequestedBy,
    DateTimeOffset Created,
    int? ReviewedByUserId,
    // Null when nobody has reviewed the transfer yet.
    UserDisplay? ReviewedBy
);

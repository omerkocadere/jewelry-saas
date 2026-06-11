using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestSummaryDto(
    int Id,
    TransferRequestStatus Status,
    string SourceStoreName,
    string TargetStoreName,
    int ItemsCount,
    string RequestedByFullName,
    DateTimeOffset Created,
    string? ReviewedByFullName
);

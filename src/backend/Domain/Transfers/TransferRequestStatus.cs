namespace KuyumSmart.Domain.Transfers;

public enum TransferRequestStatus
{
    Pending,
    Approved,
    Rejected,

    /// <summary>Cancelled by the original requester or a TenantAdmin before it was reviewed.</summary>
    Cancelled,
}

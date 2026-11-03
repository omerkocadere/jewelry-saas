namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>
/// One write to a tenant's DHL parcels at a time: an upload, a tie, an untie. Each reads what it decides on (which order
/// is free, who holds the parcel) and then writes; two at once would each read the other's old state, and could leave a
/// parcel marked tied with no order holding it.
/// </summary>
/// <remarks>
/// Held in the database, so it reaches across requests and servers, and bound to the open transaction: it is released
/// when that transaction commits or rolls back, so a server that dies never leaves a tenant held. Take it before reading
/// anything the write decides on.
/// </remarks>
public interface IDhlWriteLock
{
    /// <summary>
    /// The tenant's lock, held until the open transaction ends — false when another DHL write still holds it after a
    /// short wait.
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open: the lock would end with the statement.</exception>
    Task<bool> TryTakeAsync(CancellationToken cancellationToken);
}

namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>Asks for a shop's web-shop sync to run now, on the same queue and under the same lock as the schedule's.</summary>
public interface IOrderTrackingSyncScheduler
{
    /// <param name="refreshCatalog">Read the products again too, not only the orders.</param>
    void RunNow(int tenantId, bool refreshCatalog);
}

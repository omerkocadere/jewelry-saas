namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>Asks for a tenant's web-shop sync to run now, on the same queue and under the same lock as the schedule's.</summary>
/// <remarks>
/// What the turn is to do — the products again, every order again — is asked of the settings first
/// (<c>OrderTrackingSettings.AskForCatalog</c>, <c>RereadOrders</c>), not handed to the job: a turn that finds the
/// tenant busy leaves, and the next one, at most two minutes on, does what was asked.
/// </remarks>
public interface IOrderTrackingSyncScheduler
{
    void RunNow(int tenantId);
}

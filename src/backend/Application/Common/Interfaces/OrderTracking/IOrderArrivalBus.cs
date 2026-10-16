using System.Threading.Channels;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>A new order on the shop's panel — for the open pages to ring and refresh.</summary>
public sealed record OrderArrival(int OrderId, int Number, OrderChannel Channel, string CustomerName);

/// <summary>
/// In-process fan-out of new orders to every page a shop has open on the panel, keyed by the shop. Nothing is stored:
/// an order that arrives while no page is open is simply there the next time one is.
/// </summary>
/// <remarks>
/// Not a bell notification: a shop taking five hundred orders a week would bury the bell. One server only — the same
/// limit the notification stream has (<c>docs/platform/SSE-SCALING.md</c>).
/// </remarks>
public interface IOrderArrivalBus
{
    ChannelReader<OrderArrival> Subscribe(int tenantId);

    void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader);

    void Publish(int tenantId, OrderArrival arrival);
}

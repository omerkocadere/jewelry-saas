using System.Threading.Channels;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>
/// In-process fan-out of changes to orders already on the panel to every page a shop has open, keyed by the shop —
/// <see cref="IOrderArrivalBus"/>'s twin for what is not new. Written by the save itself
/// (<c>OrderChangeInterceptor</c>), so no command or job has to remember it.
/// </summary>
public interface IOrderChangeBus
{
    ChannelReader<OrdersChanged> Subscribe(int tenantId);

    void Unsubscribe(int tenantId, ChannelReader<OrdersChanged> reader);

    void Publish(int tenantId, OrdersChanged change);
}

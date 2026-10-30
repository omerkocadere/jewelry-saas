using System.Threading.Channels;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>
/// In-process fan-out of changes to orders already on the panel to every page a tenant has open, keyed by the tenant —
/// <see cref="IOrderArrivalBus"/>'s twin for what is not new. Written by the save itself
/// (<c>OrderChangeInterceptor</c>), so no command or job has to remember it — except a write that goes past the change
/// tracker, which says it itself: the mapping change that moves a type's stored values (<c>SetVariantMappingCommand</c>).
/// </summary>
public interface IOrderChangeBus
{
    ChannelReader<OrdersChanged> Subscribe(int tenantId);

    void Unsubscribe(int tenantId, ChannelReader<OrdersChanged> reader);

    void Publish(int tenantId, OrdersChanged change);
}

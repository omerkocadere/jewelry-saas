using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// In-process fan-out of changed orders to the pages a tenant has open on its panel, keyed by the tenant. Singleton.
/// Bounded (100, drop-oldest): every change asks the page for its whole list again, so a dropped one costs nothing the
/// next does not bring back.
/// </summary>
public sealed class OrderChangeBus : ChannelFanOutBus<OrdersChanged>, IOrderChangeBus
{
    protected override Channel<OrdersChanged> CreateChannel() =>
        Channel.CreateBounded<OrdersChanged>(
            new BoundedChannelOptions(100) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest }
        );
}

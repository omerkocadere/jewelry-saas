using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// In-process fan-out of new orders to the pages a tenant has open on its panel, keyed by the tenant. Singleton.
/// Bounded (100, drop-oldest): a page that stopped reading misses an old ring, never holds up an order being saved.
/// </summary>
public sealed class OrderArrivalBus : ChannelFanOutBus<OrderArrival>, IOrderArrivalBus
{
    protected override Channel<OrderArrival> CreateChannel() =>
        Channel.CreateBounded<OrderArrival>(
            new BoundedChannelOptions(100) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest }
        );
}

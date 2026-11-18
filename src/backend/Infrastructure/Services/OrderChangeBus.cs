using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// In-process fan-out of changed orders to the pages a tenant has open on its panel, keyed by the tenant. Singleton.
/// </summary>
/// <remarks>
/// <para><b>Bounded (100), never holding up the save that publishes.</b> A page that falls that far behind — a phone's
/// frozen tab on a connection still open — has lost a change, and the one lost may be the one that moved the possible
/// duplicates (<see cref="OrdersChanged.DuplicatesMayChange"/>), which the changes after it need not say again.</para>
/// <para><b>So the bus lets that page go</b>: the change that would drop the oldest completes the page's channel. The
/// channel still gives up what it kept, but the page's stream ends as soon as the channel does, perhaps a kept change or
/// two short. That costs nothing: the page reconnects and reads everything anew — the new stream's
/// <c>initial-state</c> is the client's resync (<c>Notifications.TabStream</c>).</para>
/// </remarks>
public sealed class OrderChangeBus : ChannelFanOutBus<OrdersChanged>, IOrderChangeBus
{
    private const int Capacity = 100;

    protected override Channel<OrdersChanged> CreateChannel()
    {
        Channel<OrdersChanged>? channel = null;
        channel = Channel.CreateBounded<OrdersChanged>(
            new BoundedChannelOptions(Capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest },
            _ => channel!.Writer.TryComplete()
        );
        return channel;
    }
}

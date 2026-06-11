using System.Threading.Channels;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// In-process pub/sub bus for QR-scan SSE events, keyed by scan-session ID. Singleton lifetime.
///
/// Channels are bounded (100) with DropOldest overflow so a lagging subscriber degrades
/// gracefully rather than blocking the publisher. All fan-out, subscription and lifetime
/// mechanics live in <see cref="ChannelFanOutBus{TEvent}"/>.
/// </summary>
public sealed class QrScanEventBus : ChannelFanOutBus<QrScanBusEvent>, IQrScanEventBus
{
    protected override Channel<QrScanBusEvent> CreateChannel() =>
        Channel.CreateBounded<QrScanBusEvent>(
            new BoundedChannelOptions(100) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest }
        );
}

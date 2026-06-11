using System.Threading.Channels;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// In-process SSE notification delivery bus, keyed by user ID. Singleton lifetime.
///
/// Channels are unbounded so no notification is dropped while a tab is briefly behind
/// (notification volume per user is low). Multiple tabs for the same user are supported via
/// the per-key channel array in <see cref="ChannelFanOutBus{TEvent}"/>, which also owns all
/// fan-out and subscription mechanics. Notifications never call Close — a user's group simply
/// empties as tabs unsubscribe.
/// </summary>
public sealed class NotificationEventBus : ChannelFanOutBus<NotificationSseEvent>, INotificationEventBus
{
    protected override Channel<NotificationSseEvent> CreateChannel() =>
        Channel.CreateUnbounded<NotificationSseEvent>(new UnboundedChannelOptions { SingleReader = true });
}

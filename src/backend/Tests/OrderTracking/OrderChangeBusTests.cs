using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
// The test namespace has a Notifications of its own.
using NotificationsEndpoint = KuyumSmart.Api.Endpoints.Notifications;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The change bus and a tab that stops reading — a phone's frozen tab on a connection still open. A change it lost may
/// have been the one that moved the possible duplicates, and the changes after it need not say so: the bus lets the tab
/// go, its channel gives up what it kept and ends, and its stream ends with it, perhaps a kept change or two short, for
/// the tab to reconnect and read everything anew (the stream's first event, <c>initial-state</c>, is the client's
/// resync).
/// </summary>
public class OrderChangeBusTests
{
    private const int Tenant = 7;

    private static readonly OrdersChanged Dismissal = new([1], DuplicatesMayChange: true);

    private static readonly OrdersChanged Stage = new([2], DuplicatesMayChange: false);

    private static readonly SseItem<string> InitialState = new("[]", eventType: "initial-state");

    /// <summary>One change that moved the duplicates, then a hundred that did not, none of them read.</summary>
    private static void FallBehind(OrderChangeBus bus)
    {
        bus.Publish(Tenant, Dismissal);
        for (var i = 0; i < 100; i++)
            bus.Publish(Tenant, Stage);
    }

    [Fact]
    public async Task A_page_that_lost_a_change_is_let_go_once_it_has_read_what_was_kept()
    {
        var bus = new OrderChangeBus();
        var page = bus.Subscribe(Tenant);
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        FallBehind(bus);
        var kept = new List<OrdersChanged>();
        await foreach (var change in page.ReadAllAsync(wait.Token))
            kept.Add(change);

        Assert.Equal(100, kept.Count);
        Assert.DoesNotContain(kept, change => change.DuplicatesMayChange);
        Assert.True(page.Completion.IsCompletedSuccessfully);
    }

    [Fact]
    public void A_page_that_keeps_reading_is_never_let_go()
    {
        var bus = new OrderChangeBus();
        var page = bus.Subscribe(Tenant);

        for (var i = 0; i < 300; i++)
        {
            bus.Publish(Tenant, Stage);
            Assert.True(page.TryRead(out _));
        }

        Assert.False(page.Completion.IsCompleted);
    }

    // The resync is the client's own after any stream that ends: it reconnects, and the new stream's initial-state
    // counts the duplicates again and has the list read anew (NotificationManager.streamResynced$).
    [Fact]
    public async Task The_stream_of_a_tab_the_bus_let_go_ends_so_the_tab_resyncs()
    {
        var changes = new OrderChangeBus();
        var tab = changes.Subscribe(Tenant);
        var unsubscribed = false;
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        FallBehind(changes);
        var sent = new List<SseItem<string>>();
        await foreach (
            var item in NotificationsEndpoint.TabStream(
                InitialState,
                Channel.CreateUnbounded<NotificationSseEvent>().Reader,
                new OrderArrivalBus().Subscribe(Tenant),
                tab,
                JsonSerializerOptions.Web,
                () => unsubscribed = true,
                NullLogger.Instance,
                request.Token
            )
        )
            sent.Add(item);

        Assert.False(request.IsCancellationRequested, "the stream ran until the request gave up");
        Assert.True(unsubscribed);
        Assert.Equal("initial-state", sent[0].EventType);
        Assert.All(sent.Skip(1), item => Assert.Equal("order-changed", item.EventType));
        Assert.DoesNotContain(sent, item => item.Data.Contains("\"duplicatesMayChange\":true"));
    }

    // A platform admin's tab has no tenant, so its order channels are finished from the start: that lets nothing go.
    [Fact]
    public async Task A_tab_whose_order_channels_were_finished_from_the_start_stays_open()
    {
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var stream = NotificationsEndpoint
            .TabStream(
                InitialState,
                Channel.CreateUnbounded<NotificationSseEvent>().Reader,
                Finished<OrderArrival>(),
                Finished<OrdersChanged>(),
                JsonSerializerOptions.Web,
                () => { },
                NullLogger.Instance,
                request.Token
            )
            .GetAsyncEnumerator(request.Token);

        Assert.True(await stream.MoveNextAsync());
        var next = stream.MoveNextAsync().AsTask();
        await Task.WhenAny(next, Task.Delay(TimeSpan.FromMilliseconds(500), request.Token));

        Assert.False(next.IsCompleted);
        await request.CancelAsync();
        Assert.False(await next);
    }

    private static ChannelReader<T> Finished<T>()
    {
        var channel = Channel.CreateUnbounded<T>();
        channel.Writer.Complete();
        return channel.Reader;
    }
}

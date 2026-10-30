using System.Net.ServerSentEvents;
using System.Threading.Channels;
using KuyumSmart.Api.Common;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The notification stream carries a tenant's new orders on the same connection: two buses drained into one reader,
/// each event keeping its own type on the wire.
/// </summary>
public class ServerSentEventStreamMergeTests
{
    private static SseItem<string> Notification(string text) => new(text, eventType: "notification");

    private static SseItem<string> Order(int id) => new(id.ToString(), eventType: "order-arrived");

    [Fact]
    public async Task BothBuses_ReachTheOneReader_EachUnderItsOwnEventType()
    {
        var notifications = Channel.CreateUnbounded<string>();
        var orders = Channel.CreateUnbounded<int>();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var merged = ServerSentEventStream.Merge(
            notifications.Reader,
            Notification,
            orders.Reader,
            Order,
            request.Token
        );
        await notifications.Writer.WriteAsync("transfer approved", request.Token);
        await orders.Writer.WriteAsync(41, request.Token);

        var received = new List<SseItem<string>>
        {
            await merged.ReadAsync(request.Token),
            await merged.ReadAsync(request.Token),
        };

        Assert.Contains(received, item => item is { EventType: "notification", Data: "transfer approved" });
        Assert.Contains(received, item => item is { EventType: "order-arrived", Data: "41" });
    }

    [Fact]
    public async Task TheMergedReader_Completes_OnceBothBusesHave()
    {
        var notifications = Channel.CreateUnbounded<string>();
        var orders = Channel.CreateUnbounded<int>();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var merged = ServerSentEventStream.Merge(
            notifications.Reader,
            Notification,
            orders.Reader,
            Order,
            request.Token
        );

        notifications.Writer.Complete();
        orders.Writer.Complete();

        Assert.False(await merged.WaitToReadAsync(request.Token));
    }

    [Fact]
    public async Task TheRequestEnding_StopsBothDrains_AndCompletesTheReader()
    {
        var notifications = Channel.CreateUnbounded<string>();
        var orders = Channel.CreateUnbounded<int>();
        using var request = new CancellationTokenSource();
        var merged = ServerSentEventStream.Merge(
            notifications.Reader,
            Notification,
            orders.Reader,
            Order,
            request.Token
        );

        await request.CancelAsync();

        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.False(await merged.WaitToReadAsync(wait.Token));
    }
}
